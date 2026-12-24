using System;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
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
            .IgnoreManyServiceProvidersWarning()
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

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_pipeline_grouping_paging_collections_conditional_and_raw_sql(KingbaseCompatibilityMode mode)
    {
        var (context, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var first = NewEntity("alpha", Guid.NewGuid());
            first.Amount = 10m;
            first.Code = "A";
            var second = NewEntity("beta", Guid.NewGuid());
            second.Amount = 20m;
            second.Active = false;
            second.Code = null;
            var third = NewEntity("gamma", Guid.NewGuid());
            third.Amount = 30m;
            third.Code = "C";
            context.Entities.AddRange(first, second, third);
            await context.SaveChangesAsync();
            await context.Entities
                .Where(entity => entity.Id == second.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entity => entity.Active, false));

            var ids = new[] { first.Id, third.Id };
            var selected = await context.Entities
                .Where(entity => ids.Contains(entity.Id))
                .OrderBy(entity => entity.Id)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(new[] { "alpha", "gamma" }, selected);

            var groups = await context.Entities
                .GroupBy(entity => entity.Active)
                .OrderBy(group => group.Key)
                .Select(group => new
                {
                    group.Key,
                    Count = group.Count(),
                    Total = group.Sum(entity => entity.Amount)
                })
                .ToListAsync();
            Assert.Equal(2, groups.Count);
            Assert.False(groups[0].Key);
            Assert.Equal(1, groups[0].Count);
            Assert.Equal(20m, groups[0].Total);
            Assert.True(groups[1].Key);
            Assert.Equal(2, groups[1].Count);
            Assert.Equal(40m, groups[1].Total);

            var page = await context.Entities
                .OrderByDescending(entity => entity.Amount)
                .ThenBy(entity => entity.Id)
                .Skip(1)
                .Take(2)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(new[] { "beta", "alpha" }, page);

            var distinct = await context.Entities
                .Select(entity => entity.Name)
                .Distinct()
                .OrderBy(name => name)
                .ToListAsync();
            Assert.Equal(new[] { "alpha", "beta", "gamma" }, distinct);

            var largerExists = await context.Entities
                .Where(entity => context.Entities.Any(other => other.Amount > entity.Amount))
                .OrderBy(entity => entity.Amount)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(new[] { "alpha", "beta" }, largerExists);

            var shaped = await context.Entities
                .OrderBy(entity => entity.Amount)
                .Select(entity => new
                {
                    entity.Name,
                    Code = entity.Code ?? "none",
                    Bucket = entity.Amount >= 20m ? "high" : "low"
                })
                .ToListAsync();
            Assert.Equal("none", shaped[1].Code);
            Assert.Equal("low", shaped[0].Bucket);
            Assert.Equal("high", shaped[1].Bucket);
            Assert.Equal("high", shaped[2].Bucket);

            var helper = context.GetService<ISqlGenerationHelper>();
            var quotedTable = helper.DelimitIdentifier(tableName, context.Schema);
            var rawSelectSql = "SELECT * FROM " + quotedTable;
            var rawNames = await context.Entities
                .FromSqlRaw(rawSelectSql)
                .Where(entity => entity.Amount >= 20m)
                .OrderBy(entity => entity.Amount)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(new[] { "beta", "gamma" }, rawNames);

            var maxSql = "SELECT MAX(" + helper.DelimitIdentifier("Amount") + ") AS "
                + helper.DelimitIdentifier("Value")
                + " FROM " + quotedTable;
            var maxAmount = await context.Database
                .SqlQueryRaw<decimal>(maxSql)
                .SingleAsync();
            Assert.Equal(30m, maxAmount);

            var deleteSql = "DELETE FROM " + quotedTable
                + " WHERE " + helper.DelimitIdentifier("Id")
                + " = " + first.Id.ToString(CultureInfo.InvariantCulture);
            var deleted = await context.Database.ExecuteSqlRawAsync(deleteSql);
            Assert.Equal(1, deleted);
            Assert.False(await context.Entities.AnyAsync(entity => entity.Id == first.Id));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_joins_set_operations_all_and_parameterized_raw_sql(KingbaseCompatibilityMode mode)
    {
        var (context, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var first = NewEntity("alpha", Guid.NewGuid());
            first.Amount = 10m;
            var second = NewEntity("beta", Guid.NewGuid());
            second.Amount = 20m;
            var third = NewEntity("gamma", Guid.NewGuid());
            third.Amount = 30m;
            context.Entities.AddRange(first, second, third);
            await context.SaveChangesAsync();

            var joined = await (
                    from entity in context.Entities
                    join other in context.Entities on entity.Active equals other.Active
                    where entity.Amount >= 20m
                    orderby entity.Amount, other.Amount
                    select entity.Name + ":" + other.Name)
                .ToListAsync();
            Assert.Equal(
                new[]
                {
                    "beta:alpha", "beta:beta", "beta:gamma",
                    "gamma:alpha", "gamma:beta", "gamma:gamma"
                },
                joined);

            var allWithinLimit = await context.Entities
                .Where(entity => context.Entities.All(other => other.Amount <= 30m))
                .OrderBy(entity => entity.Name)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(new[] { "alpha", "beta", "gamma" }, allWithinLimit);

            var allSmaller = await context.Entities
                .Where(entity => context.Entities.All(other => other.Amount <= entity.Amount))
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(new[] { "gamma" }, allSmaller);

            var high = context.Entities.Where(entity => entity.Amount >= 20m).Select(entity => entity.Name);
            var low = context.Entities.Where(entity => entity.Amount <= 20m).Select(entity => entity.Name);
            Assert.Equal(new[] { "alpha", "beta", "gamma" }, await high.Union(low).OrderBy(name => name).ToListAsync());
            Assert.Equal(new[] { "alpha", "beta", "beta", "gamma" }, await high.Concat(low).OrderBy(name => name).ToListAsync());
            Assert.Equal(new[] { "gamma" }, await high.Except(low).OrderBy(name => name).ToListAsync());
            Assert.Equal(new[] { "beta" }, await high.Intersect(low).OrderBy(name => name).ToListAsync());

            var helper = context.GetService<ISqlGenerationHelper>();
            var quotedTable = helper.DelimitIdentifier(tableName, context.Schema);
            var amountColumn = helper.DelimitIdentifier("Amount");
            var idColumn = helper.DelimitIdentifier("Id");
            var valueAlias = helper.DelimitIdentifier("Value");
            var rawSelectSql = "SELECT * FROM " + quotedTable + " WHERE " + amountColumn + " >= {0}";
            var rawNames = await context.Entities
                .FromSqlRaw(rawSelectSql, 20m)
                .OrderBy(entity => entity.Amount)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(new[] { "beta", "gamma" }, rawNames);

            var rawMaxSql = "SELECT MAX(" + amountColumn + ") AS " + valueAlias
                + " FROM " + quotedTable + " WHERE " + amountColumn + " >= {0}";
            var rawMax = await context.Database.SqlQueryRaw<decimal>(rawMaxSql, 15m).SingleAsync();
            Assert.Equal(30m, rawMax);

            var rawDeleteSql = "DELETE FROM " + quotedTable + " WHERE " + idColumn + " = {0}";
            var deleted = await context.Database.ExecuteSqlRawAsync(rawDeleteSql, first.Id);
            Assert.Equal(1, deleted);
            Assert.False(await context.Entities.AnyAsync(entity => entity.Id == first.Id));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_offset_only_paging_empty_pages_and_unordered_take(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            foreach (var name in new[] { "alpha", "beta", "gamma", "delta", "epsilon" })
            {
                context.Entities.Add(NewEntity(name, Guid.NewGuid()));
            }
            await context.SaveChangesAsync();

            Assert.Equal(
                new[] { "delta", "epsilon", "gamma" },
                await context.Entities.OrderBy(entity => entity.Name).Skip(2).Select(entity => entity.Name).ToListAsync());
            Assert.Empty(
                await context.Entities.OrderBy(entity => entity.Name).Skip(99).Select(entity => entity.Name).ToListAsync());
            Assert.Empty(
                await context.Entities.OrderBy(entity => entity.Name).Take(0).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { "epsilon", "gamma" },
                await context.Entities.OrderBy(entity => entity.Name).Skip(3).Take(10).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { "epsilon" },
                await context.Entities.OrderByDescending(entity => entity.Name).Skip(1).Take(1).Select(entity => entity.Name).ToListAsync());
            var unordered = await context.Entities.Take(2).Select(entity => entity.Name).ToListAsync();
            Assert.Equal(2, unordered.Count);
            Assert.Equal(5, await context.Entities.CountAsync());
            Assert.Equal(0, await context.Entities.CountAsync(entity => entity.Name == "none"));
            Assert.False(await context.Entities.AnyAsync(entity => entity.Name == "none"));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_string_function_translations_and_null_semantics(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            context.Entities.AddRange(
                NewEntity("  Abc Def  ", Guid.NewGuid()),
                NewEntity("Hello", Guid.NewGuid()),
                NewEntity("abcABCxyz", Guid.NewGuid()));
            await context.SaveChangesAsync();

            if (mode == KingbaseCompatibilityMode.Oracle)
            {
                await AssertOracle_string_translation_rejections(context);

                var oracleRows = await context.Entities
                    .OrderBy(entity => entity.Id)
                    .Select(entity => new
                    {
                        entity.Name,
                        Upper = entity.Name.ToUpper(),
                        Lower = entity.Name.ToLower(),
                        Index = entity.Name.IndexOf("b"),
                        HasB = entity.Name.Contains("bc"),
                        Starts = entity.Name.StartsWith("  A"),
                        Ends = entity.Name.EndsWith("  "),
                        Length = entity.Name.Length,
                        Empty = string.IsNullOrEmpty(entity.Name),
                        NullUpper = entity.Code!.ToUpper(),
                        NullEmpty = string.IsNullOrEmpty(entity.Code)
                    })
                    .ToListAsync();
                Assert.Equal(3, oracleRows.Count);
                Assert.Equal("  ABC DEF  ", oracleRows[0].Upper);
                Assert.Equal("  abc def  ", oracleRows[0].Lower);
                Assert.Equal(3, oracleRows[0].Index);
                Assert.True(oracleRows[0].HasB);
                Assert.True(oracleRows[0].Starts);
                Assert.True(oracleRows[0].Ends);
                Assert.Equal(11, oracleRows[0].Length);
                Assert.False(oracleRows[0].Empty);
                Assert.Equal(1, oracleRows[2].Index);
                Assert.Equal(9, oracleRows[2].Length);
                foreach (var row in oracleRows)
                {
                    Assert.Null(row.NullUpper);
                    Assert.True(row.NullEmpty);
                }

                var oracleMatchingNames = await context.Entities
                    .Where(entity => entity.Name.ToLower().Contains("abc"))
                    .OrderBy(entity => entity.Name)
                    .Select(entity => entity.Name)
                    .ToListAsync();
                Assert.Equal(new[] { "  Abc Def  ", "abcABCxyz" }, oracleMatchingNames);
                return;
            }

            var rows = await context.Entities
                .OrderBy(entity => entity.Id)
                .Select(entity => new
                {
                    entity.Name,
                    Upper = entity.Name.ToUpper(),
                    Lower = entity.Name.ToLower(),
                    Trimmed = entity.Name.Trim(),
                    Left = entity.Name.TrimStart(),
                    Right = entity.Name.TrimEnd(),
                    Replaced = entity.Name.Replace("l", "L"),
                    Sub1 = entity.Name.Substring(1),
                    Sub2 = entity.Name.Substring(1, 2),
                    Index = entity.Name.IndexOf("b"),
                    HasB = entity.Name.Contains("bc"),
                    Starts = entity.Name.StartsWith("  A"),
                    Ends = entity.Name.EndsWith("  "),
                    Length = entity.Name.Length,
                    Empty = string.IsNullOrEmpty(entity.Name),
                    NullUpper = entity.Code!.ToUpper(),
                    NullTrim = entity.Code!.Trim(),
                    NullReplace = entity.Code!.Replace("a", "b"),
                    NullSub = entity.Code!.Substring(1),
                    NullEmpty = string.IsNullOrEmpty(entity.Code)
                })
                .ToListAsync();

            Assert.Equal(3, rows.Count);
            Assert.Equal("  ABC DEF  ", rows[0].Upper);
            Assert.Equal("  abc def  ", rows[0].Lower);
            Assert.Equal("Abc Def", rows[0].Trimmed);
            Assert.Equal("Abc Def  ", rows[0].Left);
            Assert.Equal("  Abc Def", rows[0].Right);
            Assert.Equal("  Abc Def  ", rows[0].Replaced);
            Assert.Equal(" Abc Def  ", rows[0].Sub1);
            Assert.Equal(" A", rows[0].Sub2);
            Assert.Equal(3, rows[0].Index);
            Assert.True(rows[0].HasB);
            Assert.True(rows[0].Starts);
            Assert.True(rows[0].Ends);
            Assert.Equal(11, rows[0].Length);
            Assert.False(rows[0].Empty);

            Assert.Equal("HELLO", rows[1].Upper);
            Assert.Equal("hello", rows[1].Lower);
            Assert.Equal("Hello", rows[1].Trimmed);
            Assert.Equal("HeLLo", rows[1].Replaced);
            Assert.Equal("ello", rows[1].Sub1);
            Assert.Equal("el", rows[1].Sub2);
            Assert.Equal(-1, rows[1].Index);
            Assert.False(rows[1].HasB);
            Assert.False(rows[1].Starts);
            Assert.False(rows[1].Ends);
            Assert.Equal(5, rows[1].Length);

            Assert.Equal("ABCABCXYZ", rows[2].Upper);
            Assert.Equal("abcabcxyz", rows[2].Lower);
            Assert.Equal("abcABCxyz", rows[2].Replaced);
            Assert.Equal("bcABCxyz", rows[2].Sub1);
            Assert.Equal("bc", rows[2].Sub2);
            Assert.Equal(1, rows[2].Index);
            Assert.True(rows[2].HasB);
            Assert.Equal(9, rows[2].Length);

            foreach (var row in rows)
            {
                Assert.Null(row.NullUpper);
                Assert.Null(row.NullTrim);
                Assert.Null(row.NullReplace);
                Assert.Null(row.NullSub);
                Assert.True(row.NullEmpty);
            }

            var matchingNames = await context.Entities
                .Where(entity => entity.Name.Trim().ToLower().Contains("abc"))
                .OrderBy(entity => entity.Name)
                .Select(entity => entity.Name)
                .ToListAsync();
            Assert.Equal(new[] { "  Abc Def  ", "abcABCxyz" }, matchingNames);
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    private static async Task AssertOracle_string_translation_rejections(LiveContext context)
    {
        foreach (var rejected in new Func<Task>[]
        {
            () => context.Entities.Where(entity => entity.Name.Trim() == "x").ToListAsync(),
            () => context.Entities.Where(entity => entity.Name.TrimStart() == "x").ToListAsync(),
            () => context.Entities.Where(entity => entity.Name.TrimEnd() == "x").ToListAsync(),
            () => context.Entities.Where(entity => entity.Name.Replace("l", "L") == "x").ToListAsync(),
            () => context.Entities.Where(entity => entity.Name.Substring(1) == "x").ToListAsync(),
            () => context.Entities.Where(entity => entity.Name.Substring(1, 2) == "x").ToListAsync()
        })
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(rejected);
            Assert.Contains("could not be translated", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_math_rounding_and_temporal_function_semantics(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var amounts = new[] { 2.5m, 3.5m, -2.5m, -3.5m };
            var counts = new[] { 4ul, 9ul, 4ul, 9ul };
            var createdAt = new DateTime(2024, 2, 29, 23, 30, 0, DateTimeKind.Unspecified);
            var updatedAt = new DateTimeOffset(2024, 2, 29, 23, 30, 15, TimeSpan.FromHours(8));
            for (var index = 0; index < amounts.Length; index++)
            {
                var entity = NewEntity("row" + index, Guid.NewGuid());
                entity.Amount = amounts[index];
                entity.Count = counts[index];
                entity.CreatedAt = createdAt;
                entity.UpdatedAt = updatedAt;
                entity.Day = new DateOnly(2024, 2, 29);
                entity.Time = new TimeOnly(23, 30, 0);
                context.Entities.Add(entity);
            }
            await context.SaveChangesAsync();

            var rows = await context.Entities
                .OrderBy(entity => entity.Id)
                .Select(entity => new
                {
                    entity.Amount,
                    Abs = Math.Abs(entity.Amount),
                    Ceiling = Math.Ceiling(entity.Amount),
                    Floor = Math.Floor(entity.Amount),
                    Truncated = Math.Truncate(entity.Amount),
                    Rounded = Math.Round(entity.Amount),
                    RoundedFraction = Math.Round(entity.Amount + 0.1m),
                    Sqrt = Math.Sqrt((double)entity.Count),
                    Power = Math.Pow((double)entity.Count, 2.0)
                })
                .ToListAsync();

            Assert.Equal(4, rows.Count);
            Assert.Equal(new[] { 3m, 4m, -2m, -3m }, rows.Select(row => row.Ceiling));
            Assert.Equal(new[] { 2m, 3m, -3m, -4m }, rows.Select(row => row.Floor));
            Assert.Equal(new[] { 2m, 3m, -2m, -3m }, rows.Select(row => row.Truncated));
            Assert.Equal(new[] { 2m, 4m, -2m, -4m }, rows.Select(row => row.Rounded));
            Assert.Equal(new[] { 3m, 4m, -2m, -3m }, rows.Select(row => row.RoundedFraction));
            Assert.Equal(new[] { 2.5m, 3.5m, 2.5m, 3.5m }, rows.Select(row => row.Abs));
            Assert.Equal(new[] { 2.0, 3.0, 2.0, 3.0 }, rows.Select(row => row.Sqrt));
            Assert.Equal(new[] { 16.0, 81.0, 16.0, 81.0 }, rows.Select(row => row.Power));

            var componentRows = await context.Entities
                .OrderBy(entity => entity.Id)
                .Select(entity => new
                {
                    entity.CreatedAt.Year,
                    entity.CreatedAt.Month,
                    entity.CreatedAt.Day,
                    entity.CreatedAt.Hour,
                    entity.CreatedAt.Minute,
                    entity.CreatedAt.Second,
                    DayYear = entity.Day.Year,
                    DayMonth = entity.Day.Month,
                    DayDay = entity.Day.Day,
                    TimeHour = entity.Time.Hour,
                    TimeMinute = entity.Time.Minute,
                    TimeSecond = entity.Time.Second,
                    OffsetYear = entity.UpdatedAt!.Value.Year,
                    OffsetMonth = entity.UpdatedAt!.Value.Month,
                    OffsetDay = entity.UpdatedAt!.Value.Day,
                    OffsetHour = entity.UpdatedAt!.Value.Hour,
                    OffsetMinute = entity.UpdatedAt!.Value.Minute,
                    OffsetSecond = entity.UpdatedAt!.Value.Second
                })
                .ToListAsync();
            Assert.Equal(4, componentRows.Count);
            foreach (var row in componentRows)
            {
                Assert.Equal(2024, row.Year);
                Assert.Equal(2, row.Month);
                Assert.Equal(29, row.Day);
                Assert.Equal(23, row.Hour);
                Assert.Equal(30, row.Minute);
                Assert.Equal(0, row.Second);
                Assert.Equal(2024, row.DayYear);
                Assert.Equal(2, row.DayMonth);
                Assert.Equal(29, row.DayDay);
                Assert.Equal(23, row.TimeHour);
                Assert.Equal(30, row.TimeMinute);
                Assert.Equal(0, row.TimeSecond);
                Assert.Equal(2024, row.OffsetYear);
                Assert.Equal(2, row.OffsetMonth);
                Assert.Equal(29, row.OffsetDay);
                Assert.Equal(15, row.OffsetHour);
                Assert.Equal(30, row.OffsetMinute);
                Assert.Equal(15, row.OffsetSecond);
            }

            var addRows = await context.Entities
                .OrderBy(entity => entity.Id)
                .Select(entity => new
                {
                    AddYears = entity.CreatedAt.AddYears(1),
                    AddMonths = entity.CreatedAt.AddMonths(1),
                    AddDays = entity.CreatedAt.AddDays(1),
                    AddHours = entity.CreatedAt.AddHours(2),
                    AddMinutes = entity.CreatedAt.AddMinutes(-30),
                    AddSeconds = entity.CreatedAt.AddSeconds(30),
                    DateAddYears = entity.Day.AddYears(1),
                    DateAddMonths = entity.Day.AddMonths(1),
                    DateAddDays = entity.Day.AddDays(1),
                    TimeAddHours = entity.Time.AddHours(2),
                    TimeAddMinutes = entity.Time.AddMinutes(20),
                    OffsetAddHours = entity.UpdatedAt!.Value.AddHours(2)
                })
                .ToListAsync();
            Assert.Equal(4, addRows.Count);
            foreach (var row in addRows)
            {
                Assert.Equal(new DateTime(2025, 2, 28, 23, 30, 0, DateTimeKind.Unspecified), row.AddYears);
                Assert.Equal(new DateTime(2024, 3, 29, 23, 30, 0, DateTimeKind.Unspecified), row.AddMonths);
                Assert.Equal(new DateTime(2024, 3, 1, 23, 30, 0, DateTimeKind.Unspecified), row.AddDays);
                Assert.Equal(new DateTime(2024, 3, 1, 1, 30, 0, DateTimeKind.Unspecified), row.AddHours);
                Assert.Equal(new DateTime(2024, 2, 29, 23, 0, 0, DateTimeKind.Unspecified), row.AddMinutes);
                Assert.Equal(new DateTime(2024, 2, 29, 23, 30, 30, DateTimeKind.Unspecified), row.AddSeconds);
                Assert.Equal(new DateOnly(2025, 2, 28), row.DateAddYears);
                Assert.Equal(new DateOnly(2024, 3, 29), row.DateAddMonths);
                Assert.Equal(new DateOnly(2024, 3, 1), row.DateAddDays);
                Assert.Equal(new TimeOnly(1, 30, 0), row.TimeAddHours);
                Assert.Equal(new TimeOnly(23, 50, 0), row.TimeAddMinutes);
                Assert.Equal(new DateTimeOffset(2024, 2, 29, 17, 30, 15, TimeSpan.Zero), row.OffsetAddHours);
            }
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_collection_edges_and_interpolated_raw_sql(KingbaseCompatibilityMode mode)
    {
        var (context, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var amounts = new[] { 10m, 20m, 30m, 40m };
            var names = new[] { "alpha", "beta", "gamma", "delta" };
            var entities = new LiveEntity[4];
            for (var index = 0; index < entities.Length; index++)
            {
                entities[index] = NewEntity(names[index], Guid.NewGuid());
                entities[index].Amount = amounts[index];
            }
            entities[3].Day = new DateOnly(2024, 1, 2);
            context.Entities.AddRange(entities);
            await context.SaveChangesAsync();

            var ids = new[] { entities[0].Id, entities[2].Id, entities[0].Id };
            Assert.Equal(
                new[] { "alpha", "gamma" },
                await context.Entities.Where(entity => ids.Contains(entity.Id))
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            Assert.Empty(await context.Entities.Where(entity => Array.Empty<int>().Contains(entity.Id)).ToListAsync());
            Assert.Equal(
                new[] { "alpha" },
                await context.Entities.Where(entity => new[] { entities[0].Id, -1 }.Contains(entity.Id))
                    .Select(entity => entity.Name).ToListAsync());

            var patterns = new string?[] { "alpha", null };
            Assert.Equal(
                new[] { "alpha" },
                await context.Entities.Where(entity => patterns.Contains(entity.Name))
                    .Select(entity => entity.Name).ToListAsync());
            var uids = new[] { entities[0].Uid, entities[2].Uid };
            Assert.Equal(
                new[] { "alpha", "gamma" },
                await context.Entities.Where(entity => uids.Contains(entity.Uid))
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            var days = new[] { new DateOnly(2024, 1, 1) };
            Assert.Equal(
                new[] { "alpha", "beta", "gamma" },
                await context.Entities.Where(entity => days.Contains(entity.Day))
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            var selectedAmounts = new[] { 10m, 30m };
            Assert.Equal(
                new[] { "alpha", "gamma" },
                await context.Entities.Where(entity => selectedAmounts.Contains(entity.Amount))
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());

            var helper = context.GetService<ISqlGenerationHelper>();
            var quotedTable = helper.DelimitIdentifier(tableName, context.Schema);
            var amountColumn = helper.DelimitIdentifier("Amount");
            var nameColumn = helper.DelimitIdentifier("Name");
            var idColumn = helper.DelimitIdentifier("Id");
            var valueAlias = helper.DelimitIdentifier("Value");

            var filterSql = FormattableStringFactory.Create(
                "SELECT * FROM " + quotedTable + " WHERE " + amountColumn + " >= {0}", 20m);
            Assert.Equal(
                new[] { "beta", "gamma", "delta" },
                await context.Entities.FromSqlInterpolated(filterSql)
                    .OrderBy(entity => entity.Amount).Select(entity => entity.Name).ToListAsync());

            var injectionSql = FormattableStringFactory.Create(
                "SELECT * FROM " + quotedTable + " WHERE " + nameColumn + " = {0}", "x' OR 1=1 --");
            Assert.Empty(await context.Entities.FromSqlInterpolated(injectionSql).ToListAsync());

            var maxSql = FormattableStringFactory.Create(
                "SELECT MAX(" + amountColumn + ") AS " + valueAlias
                + " FROM " + quotedTable + " WHERE " + amountColumn + " >= {0}", 15m);
            Assert.Equal(40m, await context.Database.SqlQuery<decimal>(maxSql).SingleAsync());

            var deleteSql = FormattableStringFactory.Create(
                "DELETE FROM " + quotedTable + " WHERE " + idColumn + " = {0}", entities[0].Id);
            Assert.Equal(1, await context.Database.ExecuteSqlInterpolatedAsync(deleteSql));
            Assert.False(await context.Entities.AnyAsync(entity => entity.Id == entities[0].Id));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_arithmetic_and_conversion_semantics(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            for (var index = 0; index < 4; index++)
            {
                var entity = NewEntity("row" + index, Guid.NewGuid());
                entity.Amount = (index + 1) * 10m;
                context.Entities.Add(entity);
            }
            await context.SaveChangesAsync();

            var rows = await context.Entities
                .OrderBy(entity => entity.Id)
                .Select(entity => new
                {
                    entity.Id,
                    Add = entity.Id + 3,
                    Sub = entity.Id - 2,
                    Mul = entity.Id * 2,
                    Div = entity.Id / 2,
                    Mod = entity.Id % 3,
                    Neg = -entity.Id,
                    Long = (long)entity.Id,
                    Double = (double)entity.Amount,
                    IntAmount = (int)entity.Amount,
                    NoCode = entity.Code == null,
                    HasCode = entity.Code != null,
                    NamedCode = entity.Code ?? "none"
                })
                .ToListAsync();

            Assert.Equal(4, rows.Count);
            foreach (var row in rows)
            {
                Assert.Equal(row.Id + 3, row.Add);
                Assert.Equal(row.Id - 2, row.Sub);
                Assert.Equal(row.Id * 2, row.Mul);
                Assert.Equal(row.Id / 2, row.Div);
                Assert.Equal(row.Id % 3, row.Mod);
                Assert.Equal(-row.Id, row.Neg);
                Assert.Equal((long)row.Id, row.Long);
                Assert.Equal((double)(row.Id * 10), row.Double);
                Assert.Equal(row.Id * 10, row.IntAmount);
                Assert.True(row.NoCode);
                Assert.False(row.HasCode);
                Assert.Equal("none", row.NamedCode);
            }
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_global_filters_apply_to_queries_and_bulk_dml(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode, applyFilter: true);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var visible = NewEntity("visible", Guid.NewGuid());
            visible.Amount = 10m;
            var hidden = NewEntity("hidden", Guid.NewGuid());
            hidden.Amount = 20m;
            var other = NewEntity("other", Guid.NewGuid());
            other.Amount = 30m;
            context.Entities.AddRange(visible, hidden, other);
            await context.SaveChangesAsync();

            Assert.Equal(
                new[] { "other", "visible" },
                await context.Entities.OrderBy(entity => entity.Name).Select(entity => entity.Name).ToListAsync());
            Assert.Null(await context.Entities.SingleOrDefaultAsync(entity => entity.Name == "hidden"));
            Assert.Equal(2, await context.Entities.CountAsync());
            Assert.Equal(
                new[] { "hidden", "other", "visible" },
                await context.Entities.IgnoreQueryFilters().OrderBy(entity => entity.Name)
                    .Select(entity => entity.Name).ToListAsync());

            Assert.Equal(
                2,
                await context.Entities.ExecuteUpdateAsync(setters => setters.SetProperty(entity => entity.Amount, 99m)));
            var afterUpdate = await context.Entities.IgnoreQueryFilters().OrderBy(entity => entity.Name)
                .Select(entity => new { entity.Name, entity.Amount }).ToListAsync();
            Assert.Equal(20m, afterUpdate[0].Amount);
            Assert.Equal("hidden", afterUpdate[0].Name);
            Assert.Equal(99m, afterUpdate[1].Amount);
            Assert.Equal(99m, afterUpdate[2].Amount);

            Assert.Equal(2, await context.Entities.ExecuteDeleteAsync());
            var remaining = await context.Entities.IgnoreQueryFilters().Select(entity => entity.Name).ToListAsync();
            Assert.Equal(new[] { "hidden" }, remaining);
            Assert.Empty(await context.Entities.ToListAsync());
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_left_and_cross_joins_correlated_scalars_and_aggregates(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var amounts = new[] { 10m, 20m, 30m };
            for (var index = 0; index < amounts.Length; index++)
            {
                var entity = NewEntity("row" + index, Guid.NewGuid());
                entity.Amount = amounts[index];
                context.Entities.Add(entity);
            }
            await context.SaveChangesAsync();

            var leftJoined = await (
                    from entity in context.Entities
                    join other in context.Entities on entity.Id + 1 equals other.Id into matches
                    from match in matches.DefaultIfEmpty()
                    orderby entity.Id
                    select new { entity.Name, MatchName = match == null ? null : match.Name })
                .ToListAsync();
            Assert.Equal(3, leftJoined.Count);
            Assert.Equal("row1", leftJoined[0].MatchName);
            Assert.Equal("row2", leftJoined[1].MatchName);
            Assert.Null(leftJoined[2].MatchName);

            var crossed = await (
                    from entity in context.Entities
                    from other in context.Entities
                    orderby entity.Id, other.Id
                    select entity.Name + ":" + other.Name)
                .ToListAsync();
            Assert.Equal(
                new[]
                {
                    "row0:row0", "row0:row1", "row0:row2",
                    "row1:row0", "row1:row1", "row1:row2",
                    "row2:row0", "row2:row1", "row2:row2"
                },
                crossed);

            var lowerCounts = await context.Entities
                .OrderBy(entity => entity.Id)
                .Select(entity => new
                {
                    entity.Name,
                    LowerCount = context.Entities.Count(other => other.Amount < entity.Amount)
                })
                .ToListAsync();
            Assert.Equal(new[] { 0, 1, 2 }, lowerCounts.Select(row => row.LowerCount));

            Assert.Equal(3, await context.Entities.CountAsync());
            Assert.Equal(3L, await context.Entities.LongCountAsync());
            Assert.Equal(60m, await context.Entities.SumAsync(entity => entity.Amount));
            Assert.Equal(10m, await context.Entities.MinAsync(entity => entity.Amount));
            Assert.Equal(30m, await context.Entities.MaxAsync(entity => entity.Amount));
            Assert.Equal(20m, await context.Entities.AverageAsync(entity => entity.Amount));
            Assert.Equal(6, await context.Entities.SumAsync(entity => entity.Id));
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Type_mappings_extra_integers_floating_and_special_values(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var extremes = NewEntity("extremes", Guid.NewGuid());
            extremes.SByteValue = sbyte.MinValue;
            extremes.ByteValue = byte.MaxValue;
            extremes.ShortValue = short.MinValue;
            extremes.UShortValue = ushort.MaxValue;
            extremes.UIntValue = uint.MaxValue;
            extremes.FloatValue = 1.25f;
            extremes.DoubleValue = -1234567890.125d;

            var zeroes = NewEntity("zeroes", Guid.NewGuid());
            zeroes.SByteValue = sbyte.MaxValue;
            zeroes.ByteValue = byte.MinValue;
            zeroes.ShortValue = short.MaxValue;
            zeroes.UShortValue = ushort.MinValue;
            zeroes.UIntValue = uint.MinValue;
            zeroes.FloatValue = 0f;
            zeroes.DoubleValue = 0d;

            var special = NewEntity("special", Guid.NewGuid());
            special.FloatValue = float.NaN;
            special.DoubleValue = double.PositiveInfinity;

            var negatives = NewEntity("negatives", Guid.NewGuid());
            negatives.FloatValue = float.NegativeInfinity;
            negatives.DoubleValue = double.NaN;

            var nulls = NewEntity("nulls", Guid.NewGuid());
            if (mode != KingbaseCompatibilityMode.PostgreSql)
            {
                var rejected = NewEntity("rejected", Guid.NewGuid());
                rejected.FloatValue = float.NaN;
                rejected.DoubleValue = double.NegativeInfinity;
                context.Entities.Add(rejected);
                var rejectedException = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
                Assert.IsType<NotSupportedException>(rejectedException.InnerException);
                Assert.Contains("Non-finite", rejectedException.InnerException!.Message, StringComparison.Ordinal);
                context.Entry(rejected).State = EntityState.Detached;
            }

            context.Entities.AddRange(extremes, zeroes, nulls);
            if (mode == KingbaseCompatibilityMode.PostgreSql)
            {
                context.Entities.AddRange(special, negatives);
            }
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var rows = await context.Entities.AsNoTracking().ToDictionaryAsync(entity => entity.Name);
            Assert.Equal(mode == KingbaseCompatibilityMode.PostgreSql ? 5 : 3, rows.Count);
            var loadedExtremes = rows["extremes"];
            Assert.Equal(sbyte.MinValue, loadedExtremes.SByteValue);
            Assert.Equal(byte.MaxValue, loadedExtremes.ByteValue);
            Assert.Equal(short.MinValue, loadedExtremes.ShortValue);
            Assert.Equal(ushort.MaxValue, loadedExtremes.UShortValue);
            Assert.Equal(uint.MaxValue, loadedExtremes.UIntValue);
            Assert.Equal(1.25f, loadedExtremes.FloatValue);
            Assert.Equal(-1234567890.125d, loadedExtremes.DoubleValue);

            var loadedZeroes = rows["zeroes"];
            Assert.Equal(sbyte.MaxValue, loadedZeroes.SByteValue);
            Assert.Equal(byte.MinValue, loadedZeroes.ByteValue);
            Assert.Equal(short.MaxValue, loadedZeroes.ShortValue);
            Assert.Equal(ushort.MinValue, loadedZeroes.UShortValue);
            Assert.Equal(uint.MinValue, loadedZeroes.UIntValue);
            Assert.Equal(0f, loadedZeroes.FloatValue);
            Assert.Equal(0d, loadedZeroes.DoubleValue);

            if (mode == KingbaseCompatibilityMode.PostgreSql)
            {
                Assert.True(float.IsNaN(rows["special"].FloatValue!.Value));
                Assert.True(double.IsPositiveInfinity(rows["special"].DoubleValue!.Value));
                Assert.True(float.IsNegativeInfinity(rows["negatives"].FloatValue!.Value));
                Assert.True(double.IsNaN(rows["negatives"].DoubleValue!.Value));
            }
            Assert.Null(rows["nulls"].SByteValue);
            Assert.Null(rows["nulls"].ByteValue);
            Assert.Null(rows["nulls"].ShortValue);
            Assert.Null(rows["nulls"].UShortValue);
            Assert.Null(rows["nulls"].UIntValue);
            Assert.Null(rows["nulls"].FloatValue);
            Assert.Null(rows["nulls"].DoubleValue);

            Assert.Equal(
                new[] { "extremes" },
                await context.Entities.Where(entity => entity.UShortValue == ushort.MaxValue
                        && entity.UIntValue == uint.MaxValue
                        && entity.ShortValue == short.MinValue
                        && entity.ByteValue == byte.MaxValue
                        && entity.SByteValue == sbyte.MinValue)
                    .Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { "extremes" },
                await context.Entities.Where(entity => entity.FloatValue == 1.25f
                        && entity.DoubleValue < -1000d)
                    .Select(entity => entity.Name).ToListAsync());

            var update = await context.Entities.SingleAsync(entity => entity.Name == "zeroes");
            update.SByteValue = sbyte.MinValue + 1;
            update.ByteValue = 1;
            update.ShortValue = -2;
            update.UShortValue = 3;
            update.UIntValue = 4;
            update.FloatValue = -2.5f;
            update.DoubleValue = 3.5d;
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var updated = await context.Entities.AsNoTracking().SingleAsync(entity => entity.Name == "zeroes");
            Assert.Equal((sbyte?)(sbyte.MinValue + 1), updated.SByteValue);
            Assert.Equal((byte?)1, updated.ByteValue);
            Assert.Equal((short?)-2, updated.ShortValue);
            Assert.Equal((ushort?)3, updated.UShortValue);
            Assert.Equal((uint?)4, updated.UIntValue);
            Assert.Equal((float?)-2.5f, updated.FloatValue);
            Assert.Equal((double?)3.5d, updated.DoubleValue);
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Value_converters_and_enum_mappings_roundtrip_and_filter(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var pending = NewEntity("pending", Guid.NewGuid());
            pending.StatusNumeric = LiveStatus.Pending;
            pending.StatusText = LiveStatus.Suspended;
            var active = NewEntity("active", Guid.NewGuid());
            active.StatusNumeric = LiveStatus.Active;
            active.StatusText = LiveStatus.Pending;
            var suspended = NewEntity("suspended", Guid.NewGuid());
            suspended.StatusNumeric = LiveStatus.Suspended;
            suspended.StatusText = LiveStatus.Active;
            context.Entities.AddRange(pending, active, suspended);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var loaded = await context.Entities.AsNoTracking().OrderBy(entity => entity.Name)
                .Select(entity => new { entity.Name, entity.StatusNumeric, entity.StatusText }).ToListAsync();
            Assert.Equal(new[] { "active", "pending", "suspended" }, loaded.Select(row => row.Name));
            Assert.Equal(
                new[] { LiveStatus.Active, LiveStatus.Pending, LiveStatus.Suspended },
                loaded.Select(row => row.StatusNumeric));
            Assert.Equal(
                new[] { LiveStatus.Pending, LiveStatus.Suspended, LiveStatus.Active },
                loaded.Select(row => row.StatusText));

            Assert.Equal(
                new[] { "suspended" },
                await context.Entities.Where(entity => entity.StatusNumeric == LiveStatus.Suspended
                        && entity.StatusText == LiveStatus.Active)
                    .Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { "pending" },
                await context.Entities.Where(entity => entity.StatusText == LiveStatus.Suspended)
                    .Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { "active", "suspended" },
                await context.Entities.Where(entity => entity.StatusNumeric != LiveStatus.Pending)
                    .OrderBy(entity => entity.Name).Select(entity => entity.Name).ToListAsync());

            var updated = await context.Entities.SingleAsync(entity => entity.Name == "active");
            updated.StatusNumeric = LiveStatus.Suspended;
            updated.StatusText = LiveStatus.Suspended;
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var reloaded = await context.Entities.AsNoTracking().SingleAsync(entity => entity.Name == "active");
            Assert.Equal(LiveStatus.Suspended, reloaded.StatusNumeric);
            Assert.Equal(LiveStatus.Suspended, reloaded.StatusText);
            Assert.Equal(
                new[] { "active", "pending" },
                await context.Entities.Where(entity => entity.StatusText == LiveStatus.Suspended)
                    .OrderBy(entity => entity.Name).Select(entity => entity.Name).ToListAsync());
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Query_string_unicode_empty_whitespace_and_wildcard_boundaries(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var special = "100%_quote\\slash";
            var includeEmpty = mode != KingbaseCompatibilityMode.Oracle;
            var names = includeEmpty
                ? new[] { "", "   ", "中文", special }
                : new[] { "   ", "中文", special };
            var offset = includeEmpty ? 1 : 0;
            for (var index = 0; index < names.Length; index++)
            {
                context.Entities.Add(NewEntity(names[index], Guid.NewGuid()));
            }
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            if (mode == KingbaseCompatibilityMode.Oracle)
            {
                await AssertOracle_string_translation_rejections(context);
                var oracleRows = await context.Entities.AsNoTracking().OrderBy(entity => entity.Id)
                    .Select(entity => new
                    {
                        entity.Name,
                        Length = entity.Name.Length,
                        Upper = entity.Name.ToUpper(),
                        Lower = entity.Name.ToLower()
                    })
                    .ToListAsync();
                Assert.Equal(names.Length, oracleRows.Count);
                Assert.Equal("   ", oracleRows[offset].Name);
                Assert.Equal(3, oracleRows[offset].Length);
                Assert.Equal("   ", oracleRows[offset].Upper);
                Assert.Equal("中文", oracleRows[offset + 1].Name);
                Assert.Equal(2, oracleRows[offset + 1].Length);
                Assert.Equal("中文", oracleRows[offset + 1].Upper);
                Assert.Equal("中文", oracleRows[offset + 1].Lower);
                Assert.Equal(special, oracleRows[offset + 2].Name);
                Assert.Equal(special.Length, oracleRows[offset + 2].Length);
            }
            else
            {
                var rows = await context.Entities.AsNoTracking().OrderBy(entity => entity.Id)
                    .Select(entity => new
                    {
                        entity.Name,
                        Length = entity.Name.Length,
                        Upper = entity.Name.ToUpper(),
                        Lower = entity.Name.ToLower(),
                        Trimmed = entity.Name.Trim(),
                        TrimStart = entity.Name.TrimStart(),
                        TrimEnd = entity.Name.TrimEnd()
                    })
                    .ToListAsync();
                Assert.Equal(names.Length, rows.Count);
                if (includeEmpty)
                {
                    Assert.Equal("", rows[0].Name);
                    Assert.Equal(0, rows[0].Length);
                    Assert.Equal("", rows[0].Upper);
                    Assert.Equal("", rows[0].Trimmed);
                }

                Assert.Equal("   ", rows[offset].Name);
                Assert.Equal(3, rows[offset].Length);
                Assert.Equal("   ", rows[offset].Upper);
                Assert.Equal("", rows[offset].Trimmed);
                Assert.Equal("", rows[offset].TrimStart);
                Assert.Equal("", rows[offset].TrimEnd);
                Assert.Equal("中文", rows[offset + 1].Name);
                Assert.Equal(2, rows[offset + 1].Length);
                Assert.Equal("中文", rows[offset + 1].Upper);
                Assert.Equal("中文", rows[offset + 1].Lower);
                Assert.Equal("中文", rows[offset + 1].Trimmed);
                Assert.Equal(special, rows[offset + 2].Name);
                Assert.Equal(special.Length, rows[offset + 2].Length);
                Assert.Equal(special, rows[offset + 2].Trimmed);
            }

            if (includeEmpty)
            {
                Assert.Equal(
                    new[] { "" },
                    await context.Entities.Where(entity => entity.Name == "")
                        .Select(entity => entity.Name).ToListAsync());
            }

            Assert.Equal(
                includeEmpty ? new[] { "" } : Array.Empty<string>(),
                await context.Entities.Where(entity => string.IsNullOrEmpty(entity.Name))
                    .Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { special },
                await context.Entities.Where(entity => entity.Name.Contains("%")).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { special },
                await context.Entities.Where(entity => entity.Name.Contains("_")).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { special },
                await context.Entities.Where(entity => entity.Name.Contains("\\"))
                    .Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { special },
                await context.Entities.Where(entity => entity.Name.StartsWith("100%"))
                    .Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { special },
                await context.Entities.Where(entity => entity.Name.EndsWith("slash"))
                    .Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                new[] { "中文" },
                await context.Entities.Where(entity => entity.Name.Contains("中"))
                    .Select(entity => entity.Name).ToListAsync());
            if (mode == KingbaseCompatibilityMode.Oracle)
            {
                Assert.Equal(
                    new[] { special },
                    await context.Entities.Where(entity => entity.Name == special)
                        .Select(entity => entity.Name).ToListAsync());
            }
            else
            {
                Assert.Equal(
                    new[] { "100pct_quote\\slash" },
                    await context.Entities.Where(entity => entity.Name == special)
                        .Select(entity => entity.Name.Replace("%", "pct")).ToListAsync());
            }
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Type_mappings_temporal_precisions_and_offset_norms(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var values = NewEntity("values", Guid.NewGuid());
            values.TimestampPrecision0 = new DateTime(2024, 2, 29, 12, 34, 56, DateTimeKind.Unspecified);
            values.TimestampPrecision3 = new DateTime(2024, 2, 29, 12, 34, 56, 123, DateTimeKind.Unspecified);
            values.TimePrecision0 = new TimeOnly(23, 59, 58);
            values.TimePrecision3 = new TimeOnly(12, 34, 56, 789);
            values.OffsetPrecision3 = new DateTimeOffset(2024, 2, 29, 20, 34, 56, 123, TimeSpan.FromHours(8));
            values.DurationPrecision3 = TimeSpan.FromMilliseconds(1234);
            var nulls = NewEntity("nulls", Guid.NewGuid());
            context.Entities.AddRange(values, nulls);
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var loaded = await context.Entities.AsNoTracking().SingleAsync(entity => entity.Name == "values");
            Assert.Equal(values.TimestampPrecision0, loaded.TimestampPrecision0);
            Assert.Equal(DateTimeKind.Unspecified, loaded.TimestampPrecision0!.Value.Kind);
            Assert.Equal(values.TimestampPrecision3, loaded.TimestampPrecision3);
            Assert.Equal(values.TimePrecision0, loaded.TimePrecision0);
            Assert.Equal(values.TimePrecision3, loaded.TimePrecision3);
            Assert.NotNull(loaded.OffsetPrecision3);
            Assert.Equal(TimeSpan.Zero, loaded.OffsetPrecision3!.Value.Offset);
            Assert.Equal(new DateTime(2024, 2, 29, 12, 34, 56, 123, DateTimeKind.Utc), loaded.OffsetPrecision3.Value.UtcDateTime);
            Assert.Equal(TimeSpan.FromMilliseconds(1234), loaded.DurationPrecision3);

            var empty = await context.Entities.AsNoTracking().SingleAsync(entity => entity.Name == "nulls");
            Assert.Null(empty.TimestampPrecision0);
            Assert.Null(empty.TimestampPrecision3);
            Assert.Null(empty.TimePrecision0);
            Assert.Null(empty.TimePrecision3);
            Assert.Null(empty.OffsetPrecision3);
            Assert.Null(empty.DurationPrecision3);

            Assert.Equal(
                new[] { "values" },
                await context.Entities.Where(entity => entity.TimestampPrecision3
                        > new DateTime(2024, 2, 29, 12, 34, 56, 122, DateTimeKind.Unspecified)
                        && entity.TimePrecision3 > new TimeOnly(12, 34, 56, 788)
                        && entity.OffsetPrecision3
                            > new DateTimeOffset(2024, 2, 29, 12, 34, 56, 122, TimeSpan.Zero)
                        && entity.DurationPrecision3 > TimeSpan.FromMilliseconds(1233))
                    .Select(entity => entity.Name).ToListAsync());
        }
        finally
        {
            await context.CleanupAsync();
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
