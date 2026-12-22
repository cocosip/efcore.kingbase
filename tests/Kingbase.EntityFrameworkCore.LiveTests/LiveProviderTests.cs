using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveProviderTests
{
    public static IEnumerable<object[]> Modes()
    {
        yield return new object[] { KingbaseCompatibilityMode.PostgreSql };
        yield return new object[] { KingbaseCompatibilityMode.Oracle };
        yield return new object[] { KingbaseCompatibilityMode.MySql };
        yield return new object[] { KingbaseCompatibilityMode.SqlServer };
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task EnsureCreated_crud_defaults_computed_types_query_and_concurrency_roundtrip(
        KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            Assert.True(await context.Database.CanConnectAsync());
            Assert.Throws<NotSupportedException>(() => context.Database.EnsureDeleted());

            var first = new LiveEntity
            {
                Name = "alpha'b\\c\n中文c",
                Amount = 123.45m,
                Uid = Guid.NewGuid(),
                Payload = [0, 1, 255],
                Count = ulong.MaxValue,
                Day = new DateOnly(2024, 2, 29),
                Time = new TimeOnly(23, 59, 58),
                Duration = TimeSpan.FromMicroseconds(-1234560),
                Version = 5
            };
            context.Entities.Add(first);
            await context.SaveChangesAsync();

            Assert.True(first.Id > 0);
            Assert.True(first.Active);
            Assert.NotEqual(default, first.CreatedAt);
            if (mode != KingbaseCompatibilityMode.SqlServer)
            {
                Assert.Equal(first.Amount * 2m, first.ComputedTotal);
            }

            var uid = Guid.NewGuid();
            var second = new LiveEntity
            {
                Name = "beta's\\line\n中文",
                Code = "AB",
                Active = true,
                Amount = -9876543210.12m,
                CreatedAt = new DateTime(2024, 2, 29, 12, 34, 56, DateTimeKind.Unspecified),
                UpdatedAt = new DateTimeOffset(2024, 2, 29, 20, 34, 56, TimeSpan.FromHours(8)),
                Uid = uid,
                Payload = [255, 0, 127, 1],
                Count = 18446744073709551615UL,
                Day = new DateOnly(2000, 1, 1),
                Time = new TimeOnly(0, 0, 0),
                Duration = TimeSpan.FromMicroseconds(6543210),
                Version = 7
            };
            context.Entities.Add(second);
            await context.SaveChangesAsync();

            var loaded = await context.Entities.AsNoTracking().SingleAsync(entity => entity.Uid == uid);
            Assert.Equal("beta's\\line\n中文", loaded.Name);
            Assert.Equal("AB", (loaded.Code ?? string.Empty).TrimEnd(' '));
            Assert.Equal(-9876543210.12m, loaded.Amount);
            Assert.Equal(DateTimeKind.Unspecified, loaded.CreatedAt.Kind);
            Assert.Equal(new DateTime(2024, 2, 29, 12, 34, 56), loaded.CreatedAt);
            Assert.NotNull(loaded.UpdatedAt);
            Assert.Equal(TimeSpan.Zero, loaded.UpdatedAt!.Value.Offset);
            Assert.Equal(new DateTime(2024, 2, 29, 12, 34, 56, DateTimeKind.Utc), loaded.UpdatedAt.Value.UtcDateTime);
            Assert.Equal(uid, loaded.Uid);
            Assert.Equal(new byte[] { 255, 0, 127, 1 }, loaded.Payload);
            Assert.Equal(ulong.MaxValue, loaded.Count);
            Assert.Equal(new DateOnly(2000, 1, 1), loaded.Day);
            Assert.Equal(new TimeOnly(0, 0, 0), loaded.Time);
            Assert.Equal(TimeSpan.FromMicroseconds(6543210), loaded.Duration);
            Assert.Equal(7, loaded.Version);

            var translated = await context.Entities
                .Where(entity => entity.Id == first.Id
                    && entity.Name.Contains("alpha")
                    && entity.Name.StartsWith("alpha")
                    && entity.Name.EndsWith("c")
                    && entity.Name.Length > 3
                    && Math.Abs(entity.Amount) >= 0m
                    && entity.CreatedAt.Year >= 2000
                    && entity.Time.Hour == 23)
                .SingleAsync();
            Assert.Equal(first.Id, translated.Id);

            await using (var concurrencyContext = LiveTestSupport.CreateContext(
                mode,
                context.TableName,
                LiveTestSupport.GetSettings(mode)))
            {
                var tracked = await concurrencyContext.Entities.SingleAsync(entity => entity.Id == first.Id);
                first.Name = "first update";
                first.Version++;
                await context.SaveChangesAsync();

                tracked.Name = "stale update";
                tracked.Version++;
                await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                    () => concurrencyContext.SaveChangesAsync());
            }

            var updated = await context.Entities
                .Where(entity => entity.Id == first.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entity => entity.Name, entity => entity.Name + "!"));
            Assert.Equal(1, updated);
            var afterUpdate = await context.Entities.AsNoTracking().SingleAsync(entity => entity.Id == first.Id);
            Assert.EndsWith("!", afterUpdate.Name, StringComparison.Ordinal);

            var deleted = await context.Entities
                .Where(entity => entity.Id == second.Id)
                .ExecuteDeleteAsync();
            Assert.Equal(1, deleted);
            Assert.False(await context.Entities.AnyAsync(entity => entity.Id == second.Id));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Transactions_savepoints_rollback_and_commit(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                context.Entities.Add(NewEntity("one", Guid.NewGuid()));
                await context.SaveChangesAsync();
                await transaction.CreateSavepointAsync("ef_sp");
                context.Entities.Add(NewEntity("two", Guid.NewGuid()));
                await context.SaveChangesAsync();
                await transaction.RollbackToSavepointAsync("ef_sp");
                Assert.Equal(1, await context.Entities.CountAsync());
                await transaction.CommitAsync();
            }

            Assert.Equal(1, await context.Entities.CountAsync());

            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                context.Entities.Add(NewEntity("rolled back", Guid.NewGuid()));
                await context.SaveChangesAsync();
                await transaction.RollbackAsync();
            }

            Assert.Equal(1, await context.Entities.CountAsync());
            Assert.Single(await context.Entities.AsNoTracking().ToListAsync());
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Missing_or_mismatched_schema_fails_before_ddl(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var tableName = "L_" + Guid.NewGuid().ToString("N")[..16];
        var missingSchema = settings.Schema + "_missing_" + Guid.NewGuid().ToString("N")[..6];
        var options = new DbContextOptionsBuilder<LiveContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(missingSchema)
            .Options;
        await using var context = new LiveContext(options, tableName, missingSchema, mode);

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Database.EnsureCreatedAsync());
        Assert.Throws<NotSupportedException>(() => context.Database.EnsureDeleted());
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Migration_lock_serializes_two_contexts_and_releases_on_dispose(KingbaseCompatibilityMode mode)
    {
        var (first, _) = LiveTestSupport.CreateContext(mode);
        await using var firstContext = first;
        var (second, _) = LiveTestSupport.CreateContext(mode);
        await using var secondContext = second;

        await firstContext.Database.OpenConnectionAsync();
        await secondContext.Database.OpenConnectionAsync();
        try
        {
            var firstHistory = firstContext.GetService<IHistoryRepository>();
            var secondHistory = secondContext.GetService<IHistoryRepository>();
            using var firstLock = firstHistory.AcquireDatabaseLock();
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var waiting = secondHistory.AcquireDatabaseLockAsync(cancellation.Token);

            await Task.Delay(300);
            Assert.False(waiting.IsCompleted);

            firstLock.Dispose();
            var secondLock = await waiting.WaitAsync(TimeSpan.FromSeconds(15));
            secondLock.Dispose();
        }
        finally
        {
            await firstContext.Database.CloseConnectionAsync();
            await secondContext.Database.CloseConnectionAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Migration_lock_wait_honors_cancellation_and_context_recovers(KingbaseCompatibilityMode mode)
    {
        var (first, _) = LiveTestSupport.CreateContext(mode);
        await using var firstContext = first;
        var (second, _) = LiveTestSupport.CreateContext(mode);
        await using var secondContext = second;

        await firstContext.Database.OpenConnectionAsync();
        await secondContext.Database.OpenConnectionAsync();
        try
        {
            var firstHistory = firstContext.GetService<IHistoryRepository>();
            var secondHistory = secondContext.GetService<IHistoryRepository>();
            using var firstLock = firstHistory.AcquireDatabaseLock();
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => secondHistory.AcquireDatabaseLockAsync(cancellation.Token));

            firstLock.Dispose();
            using var retryCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var secondLock = await secondHistory.AcquireDatabaseLockAsync(retryCancellation.Token)
                .WaitAsync(TimeSpan.FromSeconds(10));
            secondLock.Dispose();
        }
        finally
        {
            await firstContext.Database.CloseConnectionAsync();
            await secondContext.Database.CloseConnectionAsync();
        }
    }

    private static LiveEntity NewEntity(string name, Guid uid)
        => new()
        {
            Name = name,
            Active = true,
            Amount = 1.00m,
            CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            Uid = uid,
            Payload = [1, 2, 3],
            Count = 1,
            Day = new DateOnly(2024, 1, 1),
            Time = new TimeOnly(1, 1, 1),
            Duration = TimeSpan.FromSeconds(1),
            Version = 1
        };
}
