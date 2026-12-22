using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveTransactionEdgeTests
{
    public static IEnumerable<object[]> Modes()
    {
        yield return [KingbaseCompatibilityMode.PostgreSql];
        yield return [KingbaseCompatibilityMode.Oracle];
        yield return [KingbaseCompatibilityMode.MySql];
        yield return [KingbaseCompatibilityMode.SqlServer];
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Row_lock_wait_cancellation_for_query_and_save_changes_preserves_state(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var (creator, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = creator;
        await creator.CreateAsync();
        try
        {
            var uid = Guid.NewGuid();
            var seed = NewLiveEntity("lock-row", uid);
            seed.Amount = 10.00m;
            creator.Entities.Add(seed);
            await creator.SaveChangesAsync();
            var id = seed.Id;
            var table = QuoteTable(mode, settings.Schema, tableName);
            var idColumn = Quote(mode, "Id");
            var nameColumn = Quote(mode, "Name");
            var amountColumn = Quote(mode, "Amount");

            await using (var locker = LiveTestSupport.CreateContext(mode, tableName, settings))
            {
                var lockSql = FormattableStringFactory.Create(
                    "UPDATE " + table + " SET " + amountColumn + " = {0} WHERE " + idColumn + " = {1}",
                    11.00m,
                    id);
                await using (var lockTransaction = await locker.Database.BeginTransactionAsync())
                {
                    Assert.Equal(1, await locker.Database.ExecuteSqlInterpolatedAsync(lockSql));
                    await using (var waiter = LiveTestSupport.CreateContext(mode, tableName, settings))
                    {
                        using var queryCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
                        var lockingQuery = FormattableStringFactory.Create(
                            "SELECT * FROM " + table + " WHERE " + idColumn + " = {0} FOR UPDATE",
                            id);
                        var watch = Stopwatch.StartNew();
                        var queryException = await Assert.ThrowsAnyAsync<Exception>(
                            () => waiter.Entities.FromSql(lockingQuery).AsNoTracking().ToListAsync(queryCts.Token));
                        watch.Stop();
                        Assert.True(
                            Contains<OperationCanceledException>(queryException)
                                || Contains<KingbaseException>(queryException),
                            $"Expected cancellation/driver error, got {queryException}");
                        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Query cancellation took {watch.Elapsed}.");

                        await lockTransaction.RollbackAsync();
                        var recovered = await waiter.Entities.AsNoTracking().SingleAsync(entity => entity.Id == id);
                        Assert.Equal(10.00m, recovered.Amount);
                    }
                }

                await using (var lockTransaction = await locker.Database.BeginTransactionAsync())
                {
                    Assert.Equal(1, await locker.Database.ExecuteSqlInterpolatedAsync(lockSql));
                    await using (var waiter = LiveTestSupport.CreateContext(mode, tableName, settings))
                    {
                        var tracked = await waiter.Entities.SingleAsync(entity => entity.Id == id);
                        tracked.Name = "uncommitted-edit";
                        using var saveCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
                        var watch = Stopwatch.StartNew();
                        var saveException = await Assert.ThrowsAnyAsync<Exception>(
                            () => waiter.SaveChangesAsync(saveCts.Token));
                        watch.Stop();
                        Assert.True(
                            Contains<OperationCanceledException>(saveException)
                                || Contains<KingbaseException>(saveException),
                            $"Expected cancellation/driver error, got {saveException}");
                        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Save cancellation took {watch.Elapsed}.");

                        await lockTransaction.RollbackAsync();
                        waiter.ChangeTracker.Clear();
                        var recovered = await waiter.Entities.AsNoTracking().SingleAsync(entity => entity.Id == id);
                        Assert.Equal("lock-row", recovered.Name);
                        Assert.Equal(10.00m, recovered.Amount);
                        Assert.Equal(1, await waiter.Entities.CountAsync());

                        var sql = FormattableStringFactory.Create(
                            "UPDATE " + table + " SET " + nameColumn + " = {0} WHERE " + idColumn + " = {1}",
                            "recovered",
                            id);
                        Assert.Equal(1, await waiter.Database.ExecuteSqlInterpolatedAsync(sql));
                        Assert.Equal(
                            "recovered",
                            await waiter.Entities.AsNoTracking().Where(entity => entity.Id == id)
                                .Select(entity => entity.Name).SingleAsync());
                    }
                }
            }
        }
        finally
        {
            await creator.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Canceled_and_aborted_commit_surface_driver_errors_without_replay(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var (context, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var seed = NewLiveEntity("commit-row", Guid.NewGuid());
            seed.Amount = 10.00m;
            context.Entities.Add(seed);
            await context.SaveChangesAsync();
            var id = seed.Id;

            await using (var cancelContext = LiveTestSupport.CreateContext(mode, tableName, settings))
            {
                await using var transaction = await cancelContext.Database.BeginTransactionAsync();
                var tracked = await cancelContext.Entities.SingleAsync(entity => entity.Id == id);
                tracked.Amount = 20.00m;
                await cancelContext.SaveChangesAsync();
                var canceled = new CancellationToken(canceled: true);
                var cancelException = await Assert.ThrowsAnyAsync<Exception>(
                    () => transaction.CommitAsync(canceled));
                Assert.True(
                    Contains<OperationCanceledException>(cancelException),
                    $"Expected cancellation from canceled commit, got {cancelException}");
                await transaction.RollbackAsync();
                cancelContext.ChangeTracker.Clear();
                Assert.Equal(
                    10.00m,
                    await cancelContext.Entities.AsNoTracking().Where(entity => entity.Id == id)
                        .Select(entity => entity.Amount).SingleAsync());
            }

            await using (var abortedContext = LiveTestSupport.CreateContext(mode, tableName, settings))
            {
                await using var transaction = await abortedContext.Database.BeginTransactionAsync();
                var tracked = await abortedContext.Entities.SingleAsync(entity => entity.Id == id);
                tracked.Amount = 30.00m;
                await abortedContext.SaveChangesAsync();
                var missing = QuoteTable(mode, settings.Schema, tableName + "_missing");
#pragma warning disable EF1003 // Table identifier is test-generated and provider-quoted.
                var statement = await Assert.ThrowsAnyAsync<Exception>(
                    () => abortedContext.Database.ExecuteSqlRawAsync("SELECT * FROM " + missing));
#pragma warning restore EF1003
                Assert.True(
                    Contains<KingbaseException>(statement),
                    $"Expected driver statement error, got {statement}");
                var commitException = await Record.ExceptionAsync(() => transaction.CommitAsync());
                Assert.NotNull(commitException);
                Assert.True(
                    Contains<KingbaseException>(commitException)
                        || Contains<KingbaseTransactionException>(commitException)
                        || Contains<OperationCanceledException>(commitException),
                    $"Expected driver transaction error, got {commitException}");
            }
            using var verify = LiveTestSupport.CreateContext(mode, tableName, settings);
            Assert.Equal(
                10.00m,
                await verify.Entities.AsNoTracking().Where(entity => entity.Id == id)
                    .Select(entity => entity.Amount).SingleAsync());
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    private static LiveEntity NewLiveEntity(string name, Guid uid)
        => new()
        {
            Name = name,
            Active = true,
            Amount = 1.00m,
            CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            UpdatedAt = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.FromHours(8)),
            Uid = uid,
            Payload = [1, 2, 3],
            Count = 1,
            Day = new DateOnly(2024, 1, 1),
            Time = new TimeOnly(1, 1, 1),
            Duration = TimeSpan.FromSeconds(1),
            Version = 1,
            StatusNumeric = LiveStatus.Active,
            StatusText = LiveStatus.Active
        };

    private static string Quote(KingbaseCompatibilityMode mode, string identifier)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle => "\"" + identifier + "\"",
            KingbaseCompatibilityMode.MySql => "`" + identifier + "`",
            KingbaseCompatibilityMode.SqlServer => "[" + identifier + "]",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

    private static string QuoteTable(KingbaseCompatibilityMode mode, string schema, string table)
        => Quote(mode, schema) + "." + Quote(mode, table);

    private static bool Contains<TExpected>(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is TExpected)
            {
                return true;
            }
        }

        return false;
    }
}
