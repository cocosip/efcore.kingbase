using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using KingbaseConnector;
using Kingbase.EntityFrameworkCore.Design;
using Kingbase.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Design.Internal;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Scaffolding;
using Microsoft.EntityFrameworkCore.Scaffolding.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;
using Mode = Kingbase.EntityFrameworkCore.KingbaseCompatibilityMode;

namespace Kingbase.EntityFrameworkCore.LiveTests;

internal static class PromotedLiveSupport
{
    public static string Prefix(string tag)
        => "lp" + tag + "_" + Guid.NewGuid().ToString("N")[..12];

    public static async Task WithOwnedTables(
        LiveSettings settings,
        Mode mode,
        string[] creationOrderNames,
        Func<Task> run)
    {
        await using var catalog = new DbContext(
            new DbContextOptionsBuilder<DbContext>()
                .UseKingbase(settings.ConnectionString, mode)
                .IgnoreManyServiceProvidersWarning()
                .Options);
        var helper = catalog.GetService<ISqlGenerationHelper>();
        var scopeSql = "SELECT current_schema() AS " + helper.DelimitIdentifier("Value");
        var sessionSchema = (await catalog.Database.SqlQueryRaw<string>(scopeSql).ToListAsync()).Single();
        if (!string.Equals(sessionSchema, settings.Schema, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Session current schema '{sessionSchema}' does not match configured schema '{settings.Schema}'.");
        }

        async Task<bool> ExistsAsync(string name)
        {
#pragma warning disable EF1003 // Catalog lookup with a fixed statement and generated test-owned identifier.
            var sql = "SELECT c.relname AS " + helper.DelimitIdentifier("Value")
                + " FROM pg_catalog.pg_class c"
                + " JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace"
                + " WHERE n.nspname = current_schema() AND c.relkind IN ('r', 'p') AND c.relname = {0}";
            return (await catalog.Database.SqlQueryRaw<string>(sql, name).ToListAsync()).Count != 0;
#pragma warning restore EF1003
        }

        foreach (var name in creationOrderNames)
        {
            if (await ExistsAsync(name))
            {
                throw new InvalidOperationException($"Test object {name} already exists.");
            }
        }

        Exception? primaryFailure = null;
        try
        {
            await run();
        }
        catch (Exception error)
        {
            primaryFailure = error;
            throw;
        }
        finally
        {
            var cleanupFailures = new List<Exception>();
            foreach (var name in creationOrderNames.Reverse())
            {
                try
                {
                    if (await ExistsAsync(name))
                    {
#pragma warning disable EF1003 // Test-generated identifier quoted by the provider helper.
                        await catalog.Database.ExecuteSqlRawAsync("DROP TABLE " + helper.DelimitIdentifier(name));
#pragma warning restore EF1003
                    }
                }
                catch (Exception error)
                {
                    cleanupFailures.Add(error);
                }
            }

            if (cleanupFailures.Count != 0)
            {
                if (primaryFailure is not null)
                {
                    cleanupFailures.Insert(0, primaryFailure);
                }

                throw new AggregateException(cleanupFailures);
            }
        }
    }

    public static DbContextOptions<TContext> Options<TContext>(
        LiveSettings settings,
        Mode mode,
        Action<DbContextOptionsBuilder<TContext>>? configure = null)
        where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .EnableServiceProviderCaching(false)
            .IgnoreManyServiceProvidersWarning();
        configure?.Invoke(builder);
        return builder.Options;
    }
}

public sealed class LivePromotedModelTests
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
    public async Task Named_query_filters_support_selective_disable_and_dynamic_context_values(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("nf");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var options = PromotedLiveSupport.Options<NamedFilterContext>(settings, mode);
            await using var context = new NamedFilterContext(options, table);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            context.Rows.AddRange(
                new NamedFilterRow { Id = 1, Workspace = 1, Active = true, Label = "one" },
                new NamedFilterRow { Id = 2, Workspace = 1, Active = false, Label = "two" },
                new NamedFilterRow { Id = 3, Workspace = 2, Active = true, Label = "three" },
                new NamedFilterRow { Id = 4, Workspace = 2, Active = false, Label = "four" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            Assert.Equal([1], await context.Rows.AsNoTracking().Select(row => row.Id).ToListAsync());
            Assert.Equal(
                [1, 2],
                await context.Rows.IgnoreQueryFilters(["Active"]).AsNoTracking().OrderBy(row => row.Id).Select(row => row.Id).ToListAsync());
            Assert.Equal(
                [1, 3],
                await context.Rows.IgnoreQueryFilters(["Workspace"]).AsNoTracking().OrderBy(row => row.Id).Select(row => row.Id).ToListAsync());
            Assert.Equal(
                [1, 2, 3, 4],
                await context.Rows.IgnoreQueryFilters().AsNoTracking().OrderBy(row => row.Id).Select(row => row.Id).ToListAsync());

            context.Workspace = 2;
            Assert.Equal([3], await context.Rows.AsNoTracking().Select(row => row.Id).ToListAsync());
            Assert.Equal(
                [3, 4],
                await context.Rows.IgnoreQueryFilters(["Active"]).AsNoTracking().Select(row => row.Id).ToListAsync());
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Tpt_inheritance_crud_preserves_derived_rows(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var prefix = PromotedLiveSupport.Prefix("tpt");
        var tables = new[] { prefix + "base", prefix + "car", prefix + "truck" };
        await PromotedLiveSupport.WithOwnedTables(settings, mode, tables, async () =>
        {
            var options = PromotedLiveSupport.Options<TptContext>(settings, mode);
            await using var context = new TptContext(options, prefix);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            context.Assets.AddRange(
                new TptCar { Id = 1, Name = "car", Doors = 4 },
                new TptTruck { Id = 2, Name = "truck", Capacity = 7 });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var assets = await context.Assets.AsNoTracking().OrderBy(asset => asset.Id).ToListAsync();
            Assert.Equal(2, assets.Count);
            Assert.Equal((1, "car", 4), (assets[0].Id, assets[0].Name, Assert.IsType<TptCar>(assets[0]).Doors));
            Assert.Equal((2, "truck", 7), (assets[1].Id, assets[1].Name, Assert.IsType<TptTruck>(assets[1]).Capacity));

            var car = await context.Assets.OfType<TptCar>().SingleAsync(asset => asset.Id == 1);
            car.Doors = 2;
            car.Name = "updated";
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var updated = await context.Assets.OfType<TptCar>().AsNoTracking().SingleAsync();
            Assert.Equal((1, "updated", 2), (updated.Id, updated.Name, updated.Doors));
            Assert.Equal("truck", (await context.Assets.OfType<TptTruck>().AsNoTracking().SingleAsync()).Name);

            context.Assets.Remove(await context.Assets.SingleAsync(asset => asset.Id == 2));
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            Assert.Equal(1, await context.Assets.CountAsync());
            Assert.Equal(0, await context.Assets.OfType<TptTruck>().CountAsync());
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Tpc_inheritance_crud_uses_concrete_tables(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var prefix = PromotedLiveSupport.Prefix("tpc");
        var tables = new[] { prefix + "shape", prefix + "circle", prefix + "square" };
        await PromotedLiveSupport.WithOwnedTables(settings, mode, tables, async () =>
        {
            var options = PromotedLiveSupport.Options<TpcContext>(settings, mode);
            await using var context = new TpcContext(options, prefix);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            context.Shapes.AddRange(
                new TpcCircle { Id = 1, Name = "circle", Radius = 2.5m },
                new TpcSquare { Id = 2, Name = "square", Side = 3.0m });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var shapes = await context.Shapes.AsNoTracking().OrderBy(shape => shape.Id).ToListAsync();
            Assert.Equal(2, shapes.Count);
            Assert.Equal((1, "circle", 2.5m), (shapes[0].Id, shapes[0].Name, Assert.IsType<TpcCircle>(shapes[0]).Radius));
            Assert.Equal((2, "square", 3.0m), (shapes[1].Id, shapes[1].Name, Assert.IsType<TpcSquare>(shapes[1]).Side));

            var circle = await context.Shapes.OfType<TpcCircle>().SingleAsync(shape => shape.Id == 1);
            circle.Radius = 4.0m;
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            Assert.Equal(4.0m, (await context.Shapes.OfType<TpcCircle>().AsNoTracking().SingleAsync()).Radius);

            context.Shapes.Remove(await context.Shapes.SingleAsync(shape => shape.Id == 2));
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            Assert.Equal(1, await context.Shapes.CountAsync());
            Assert.Equal(0, await context.Shapes.OfType<TpcSquare>().CountAsync());
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Entity_splitting_crud_updates_main_and_fragment_tables(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var prefix = PromotedLiveSupport.Prefix("spl");
        var tables = new[] { prefix + "main", prefix + "detail" };
        await PromotedLiveSupport.WithOwnedTables(settings, mode, tables, async () =>
        {
            var options = PromotedLiveSupport.Options<SplittingContext>(settings, mode);
            await using var context = new SplittingContext(options, prefix);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            context.Rows.Add(new SplitRow { Name = "main", Detail = "detail", Extra = "extra" });
            await context.SaveChangesAsync();
            Assert.True(context.Rows.Single().Id > 0);
            context.ChangeTracker.Clear();

            var loaded = await context.Rows.AsNoTracking().SingleAsync();
            Assert.Equal(("main", "detail", "extra"), (loaded.Name, loaded.Detail, loaded.Extra));

            var tracked = await context.Rows.SingleAsync();
            tracked.Name = "renamed";
            tracked.Detail = "changed";
            tracked.Extra = "changed-extra";
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var updated = await context.Rows.AsNoTracking().SingleAsync();
            Assert.Equal(("renamed", "changed", "changed-extra"), (updated.Name, updated.Detail, updated.Extra));

            context.Rows.Remove(await context.Rows.SingleAsync());
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            Assert.Equal(0, await context.Rows.CountAsync());
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Keyless_ToSqlQuery_mapping_reads_read_only_rows_without_ddl(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var prefix = PromotedLiveSupport.Prefix("sqlq");
        var sourceTable = prefix + "src";
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [sourceTable], async () =>
        {
            var options = PromotedLiveSupport.Options<KeylessSqlQueryContext>(settings, mode);
            await using var context = new KeylessSqlQueryContext(options, sourceTable, settings.Schema);
            var script = context.Database.GenerateCreateScript();
            Assert.Contains(sourceTable, script, StringComparison.Ordinal);
            Assert.DoesNotContain("CREATE VIEW", script, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("keyless_sql", script, StringComparison.OrdinalIgnoreCase);

            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            context.Sources.AddRange(
                new ViewSourceRow { Id = 1, Name = "alpha" },
                new ViewSourceRow { Id = 2, Name = "beta" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var rows = await context.SqlRows.AsNoTracking()
                .Where(row => row.Name.StartsWith("a"))
                .OrderBy(row => row.Id)
                .Select(row => new { row.Id, row.Name })
                .ToListAsync();
            var row = Assert.Single(rows);
            Assert.Equal((1, "alpha"), (row.Id, row.Name));
            Assert.Throws<InvalidOperationException>(
                () => context.SqlRows.Add(new KeylessSqlRow { Id = 3, Name = "gamma" }));
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Keyless_view_query_is_read_only_and_not_in_ddl(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var prefix = PromotedLiveSupport.Prefix("view");
        var sourceTable = prefix + "src";
        var viewTable = prefix + "vw";
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [sourceTable], async () =>
        {
            var options = PromotedLiveSupport.Options<KeylessViewContext>(settings, mode);
            await using var context = new KeylessViewContext(options, sourceTable, viewTable);
            var script = context.Database.GenerateCreateScript();
            Assert.Contains(sourceTable, script, StringComparison.Ordinal);
            Assert.DoesNotContain(viewTable, script, StringComparison.Ordinal);
            Assert.DoesNotContain("CREATE VIEW", script, StringComparison.OrdinalIgnoreCase);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            context.Sources.AddRange(
                new ViewSourceRow { Id = 1, Name = "alpha" },
                new ViewSourceRow { Id = 2, Name = "beta" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var helper = context.GetService<ISqlGenerationHelper>();
#pragma warning disable EF1003 // Identifiers are test-generated and quoted with the provider helper.
            var createView = "CREATE VIEW " + helper.DelimitIdentifier(viewTable) + " AS SELECT "
                + helper.DelimitIdentifier("Id") + ", " + helper.DelimitIdentifier("Name")
                + " FROM " + helper.DelimitIdentifier(sourceTable);
#pragma warning restore EF1003
            var created = false;
            try
            {
                await context.Database.ExecuteSqlRawAsync(createView);
                created = true;
                var rows = await context.ViewRows.AsNoTracking()
                    .Where(row => row.Name.StartsWith("a"))
                    .OrderBy(row => row.Id)
                    .Select(row => new { row.Id, row.Name })
                    .ToListAsync();
                var row = Assert.Single(rows);
                Assert.Equal((1, "alpha"), (row.Id, row.Name));

                var exception = Assert.Throws<InvalidOperationException>(
                    () => context.ViewRows.Add(new KeylessViewRow { Id = 3, Name = "gamma" }));
                Assert.Contains("keyless", exception.Message, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(2, await context.ViewRows.CountAsync());
            }
            finally
            {
                if (created)
                {
#pragma warning disable EF1003 // Test-generated identifier quoted with the provider helper.
                    await context.Database.ExecuteSqlRawAsync("DROP VIEW " + helper.DelimitIdentifier(viewTable));
#pragma warning restore EF1003
                }
            }
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Seeding_callbacks_run_on_create_and_stay_idempotent(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var syncTable = PromotedLiveSupport.Prefix("seeds");
        var syncObserver = new SeedObserver();
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [syncTable], async () =>
        {
            var options = PromotedLiveSupport.Options<SeedingContext>(
                settings,
                mode,
                builder => builder.UseSeeding((context, seeded) =>
                {
                    syncObserver.SyncCalls++;
                    syncObserver.LastSeededArgument = seeded;
                    var db = (SeedingContext)context;
                    if (!db.Rows.Any())
                    {
                        db.Rows.Add(new SeedingRow { Id = 1, Label = "seeded-sync" });
                        db.SaveChanges();
                    }
                }));
            await using (var context = new SeedingContext(options, syncTable))
            {
                Assert.True(context.Database.EnsureCreated());
                Assert.Equal(1, await context.Rows.CountAsync());
            }

            await using (var second = new SeedingContext(options, syncTable))
            {
                Assert.False(second.Database.EnsureCreated());
                Assert.Equal(1, await second.Rows.CountAsync());
            }

            Assert.Equal(2, syncObserver.SyncCalls);
        });

        var asyncTable = PromotedLiveSupport.Prefix("seeda");
        var asyncObserver = new SeedObserver();
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [asyncTable], async () =>
        {
            var options = PromotedLiveSupport.Options<SeedingContext>(
                settings,
                mode,
                builder => builder.UseAsyncSeeding(async (context, seeded, cancellationToken) =>
                {
                    asyncObserver.AsyncCalls++;
                    asyncObserver.LastSeededArgument = seeded;
                    var db = (SeedingContext)context;
                    if (!await db.Rows.AnyAsync(cancellationToken))
                    {
                        db.Rows.Add(new SeedingRow { Id = 1, Label = "seeded-async" });
                        await db.SaveChangesAsync(cancellationToken);
                    }
                }));
            await using (var context = new SeedingContext(options, asyncTable))
            {
                Assert.True(await context.Database.EnsureCreatedAsync());
                Assert.Equal("seeded-async", (await context.Rows.SingleAsync()).Label);
            }

            await using (var second = new SeedingContext(options, asyncTable))
            {
                Assert.False(await second.Database.EnsureCreatedAsync());
                Assert.Equal(1, await second.Rows.CountAsync());
            }

            Assert.Equal(2, asyncObserver.AsyncCalls);
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public Task Seeding_failure_propagates_without_persisting_partial_rows(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("seedf");
        return PromotedLiveSupport.WithOwnedTables(settings, mode, [table], () =>
        {
            var options = PromotedLiveSupport.Options<SeedingContext>(
                settings,
                mode,
                builder => builder.UseSeeding((context, _) =>
                {
                    var db = (SeedingContext)context;
                    db.Rows.Add(new SeedingRow { Id = 1, Label = "partial" });
                    db.SaveChanges();
                    throw new InvalidOperationException("seed-failure");
                }));
            using (var context = new SeedingContext(options, table))
            {
                var exception = Assert.Throws<InvalidOperationException>(
                    () => context.Database.EnsureCreated());
                Assert.Contains("seed-failure", exception.ToString(), StringComparison.Ordinal);
            }

            var inspectOptions = PromotedLiveSupport.Options<SeedingContext>(settings, mode);
            using var inspect = new SeedingContext(inspectOptions, table);
            inspect.Database.EnsureCreated();
            Assert.Equal(0, inspect.Rows.Count());
            return Task.CompletedTask;
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Ambient_transaction_scope_enlists_commits_and_rolls_back_one_resource(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("amb");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var options = PromotedLiveSupport.Options<AmbientContext>(settings, mode);
            await using var context = new AmbientContext(options, table);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            var scopeOptions = new TransactionOptions
            {
                IsolationLevel = IsolationLevel.ReadCommitted,
                Timeout = TimeSpan.FromSeconds(30)
            };

            using (var scope = new TransactionScope(
                TransactionScopeOption.Required,
                scopeOptions,
                TransactionScopeAsyncFlowOption.Enabled))
            {
                context.Rows.Add(new AmbientRow { Id = 1, Label = "committed" });
                await context.SaveChangesAsync();
                scope.Complete();
            }

            using (var scope = new TransactionScope(
                TransactionScopeOption.Required,
                scopeOptions,
                TransactionScopeAsyncFlowOption.Enabled))
            {
                context.Rows.Add(new AmbientRow { Id = 2, Label = "rolled-back" });
                await context.SaveChangesAsync();
            }

            context.Rows.Add(new AmbientRow { Id = 3, Label = "after-scope" });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var rows = await context.Rows.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
            Assert.Equal([1, 3], rows.Select(row => row.Id).ToArray());
            Assert.Equal("committed", rows[0].Label);
            Assert.Equal("after-scope", rows[1].Label);
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Ambient_transaction_scope_timeout_aborts_rolls_back_and_releases_connection(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("ambto");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var options = PromotedLiveSupport.Options<AmbientContext>(settings, mode);
            await using var context = new AmbientContext(options, table);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            var aborted = false;
            try
            {
                using var scope = new TransactionScope(
                    TransactionScopeOption.Required,
                    new TransactionOptions
                    {
                        IsolationLevel = IsolationLevel.ReadCommitted,
                        Timeout = TimeSpan.FromMilliseconds(500)
                    },
                    TransactionScopeAsyncFlowOption.Enabled);
                context.Rows.Add(new AmbientRow { Id = 1, Label = "timed-out" });
                await context.SaveChangesAsync();
                await Task.Delay(1200);
                try
                {
                    await context.Rows.CountAsync();
                }
                catch (TransactionAbortedException)
                {
                    aborted = true;
                }
                catch (InvalidOperationException exception)
                    when (exception.Message.Contains("system transaction is not active", StringComparison.OrdinalIgnoreCase))
                {
                    aborted = true;
                }
                if (!aborted)
                {
                    scope.Complete();
                }
            }
            catch (TransactionException)
            {
                aborted = true;
            }

            Assert.True(aborted, "A timed-out TransactionScope must abort.");
            Assert.Equal(System.Data.ConnectionState.Closed, context.Database.GetDbConnection().State);
            context.ChangeTracker.Clear();
            Assert.Equal(0, await context.Rows.CountAsync());
            context.Rows.Add(new AmbientRow { Id = 2, Label = "after-timeout" });
            await context.SaveChangesAsync();
            Assert.Equal("after-timeout", (await context.Rows.AsNoTracking().SingleAsync()).Label);
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Opt_in_batching_matches_single_command_results_and_keeps_failure_rollback(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var batchTable = PromotedLiveSupport.Prefix("bat");
        var baselineTable = PromotedLiveSupport.Prefix("base");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [batchTable, baselineTable], async () =>
        {
            var batchObserver = new CommandCounter();
            var batchOptions = PromotedLiveSupport.Options<BatchContext>(
                settings,
                mode,
                builder => builder.EnableKingbaseBatching(3).AddInterceptors(batchObserver));
            await using var batched = new BatchContext(batchOptions, batchTable);
            await batched.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

            var baselineObserver = new CommandCounter();
            var baselineOptions = PromotedLiveSupport.Options<BatchContext>(
                settings,
                mode,
                builder => builder.AddInterceptors(baselineObserver));
            await using var baseline = new BatchContext(baselineOptions, baselineTable);
            await baseline.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

            for (var index = 0; index < 5; index++)
            {
                batched.Rows.Add(new BatchRow { Name = "row-" + index, Version = 1 });
                baseline.Rows.Add(new BatchRow { Name = "row-" + index, Version = 1 });
            }
            await batched.SaveChangesAsync();
            await baseline.SaveChangesAsync();
            Assert.Equal(2, batchObserver.ReaderCommands);
            Assert.Equal(5, baselineObserver.ReaderCommands);
            Assert.Equal(5, batched.Rows.Select(row => row.Id).Distinct().Count());
            Assert.All(batched.Rows, row =>
            {
                Assert.True(row.Id > 0);
                Assert.True(row.Active);
            });
            Assert.Equal(
                await baseline.Rows.AsNoTracking().OrderBy(row => row.Name).Select(row => new { row.Name, row.Active }).ToListAsync(),
                await batched.Rows.AsNoTracking().OrderBy(row => row.Name).Select(row => new { row.Name, row.Active }).ToListAsync());
            batched.ChangeTracker.Clear();
            baseline.ChangeTracker.Clear();

            var tracked = await batched.Rows.OrderBy(row => row.Id).ToListAsync();
            var rowsToUpdate = tracked.Take(3).ToList();
            foreach (var row in rowsToUpdate)
            {
                row.Name = "updated-" + row.Name;
            }
            await batched.SaveChangesAsync();
            batched.ChangeTracker.Clear();
            Assert.Equal(
                ["updated-row-0", "updated-row-1", "updated-row-2", "row-3", "row-4"],
                await batched.Rows.AsNoTracking().OrderBy(row => row.Id).Select(row => row.Name).ToArrayAsync());

            tracked = await batched.Rows.OrderBy(row => row.Id).ToListAsync();
            var stale = tracked[1];
            foreach (var row in tracked.Take(3))
            {
                row.Name = "rolled-back-" + row.Id;
            }
            await batched.Rows.Where(row => row.Id == stale.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Version, 2));
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => batched.SaveChangesAsync());
            batched.ChangeTracker.Clear();
            var afterFailure = await batched.Rows.AsNoTracking().OrderBy(row => row.Id).ToListAsync();
            Assert.Equal(2, afterFailure[1].Version);
            Assert.Equal(
                ["updated-row-0", "updated-row-1", "updated-row-2", "row-3", "row-4"],
                afterFailure.Select(row => row.Name).ToArray());
            Assert.All(afterFailure.Where(row => row.Id != stale.Id), row => Assert.Equal(1, row.Version));

            batched.Rows.RemoveRange(afterFailure);
            await batched.SaveChangesAsync();
            batched.ChangeTracker.Clear();
            Assert.Equal(0, await batched.Rows.CountAsync());
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Opt_in_retry_only_retries_allowlisted_transient_errors_and_never_migrations(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("ret");
        var ddlTable = PromotedLiveSupport.Prefix("retddl");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table, ddlTable], async () =>
        {
            var commandInterceptor = new RetryCommandInterceptor();
            var commitInterceptor = new CommitFailureInterceptor();
            var options = PromotedLiveSupport.Options<AmbientContext>(
                settings,
                mode,
                builder => builder
                    .EnableKingbaseRetryOnFailure(3, TimeSpan.Zero)
                    .AddInterceptors(commandInterceptor, commitInterceptor));
            await using var context = new AmbientContext(options, table);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            context.Rows.Add(new AmbientRow { Id = 1, Label = "seed" });
            await context.SaveChangesAsync();

            commandInterceptor.Arm("40001", 2);
            var attempts = 0;
            var count = await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                attempts++;
                return await context.Rows.CountAsync();
            });
            Assert.Equal(3, attempts);
            Assert.Equal(1, count);
            Assert.Equal(3, commandInterceptor.Attempts);

            commandInterceptor.Arm("08006", 2);
            var nonTransientAttempts = 0;
            await Assert.ThrowsAsync<StubDbException>(() =>
                context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
                {
                    nonTransientAttempts++;
                    return await context.Rows.CountAsync();
                }));
            Assert.Equal(1, nonTransientAttempts);
            Assert.Equal(1, commandInterceptor.Attempts);

            var cancelledAttempts = 0;
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
                {
                    cancelledAttempts++;
                    await Task.Yield();
                    throw new OperationCanceledException("cancelled");
                }));
            Assert.Equal(1, cancelledAttempts);

            var executor = context.GetService<IMigrationCommandExecutor>();
            var model = context.GetService<IDesignTimeModel>().Model;
            var ddlOperation = new CreateTableOperation
            {
                Name = ddlTable,
                Columns = { new AddColumnOperation { Name = "Id", ClrType = typeof(int), IsNullable = false } }
            };
            var commands = context.GetService<IMigrationsSqlGenerator>().Generate([ddlOperation], model);
            commandInterceptor.Arm("40001", 1);
            var ddlAttempts = 0;
            await Assert.ThrowsAsync<StubDbException>(() =>
                context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
                {
                    ddlAttempts++;
                    await executor.ExecuteNonQueryAsync(commands, context.GetService<IRelationalConnection>());
                }));
            Assert.Equal(1, ddlAttempts);
            Assert.Equal(1, commandInterceptor.Attempts);

            commitInterceptor.Arm("08006", 1);
            var commitAttempts = 0;
            await Assert.ThrowsAsync<StubDbException>(() =>
                context.Database.CreateExecutionStrategy().ExecuteInTransactionAsync(
                    async cancellationToken =>
                    {
                        commitAttempts++;
                        context.Rows.Add(new AmbientRow { Id = 2, Label = "unknown" });
                        await context.SaveChangesAsync(cancellationToken);
                    },
                    cancellationToken => Task.FromResult(false),
                    CancellationToken.None));
            Assert.Equal(1, commitAttempts);
            Assert.Equal(1, commitInterceptor.CommitAttempts);
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Lazy_loading_proxies_load_references_and_collections(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var blogsTable = PromotedLiveSupport.Prefix("lazyb");
        var postsTable = PromotedLiveSupport.Prefix("lazyp");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [blogsTable, postsTable], async () =>
        {
            var options = PromotedLiveSupport.Options<LazyContext>(
                settings,
                mode,
                builder => builder.UseLazyLoadingProxies());
            await using var context = new LazyContext(options, blogsTable, postsTable);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            context.Blogs.Add(new LazyBlog
            {
                Id = 1,
                Name = "root",
                Posts = [new LazyPost { Id = 1, BlogId = 1, Title = "first" }]
            });
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            var blog = await context.Blogs.SingleAsync();
            Assert.NotEqual(typeof(LazyBlog), blog.GetType());
            Assert.Equal("first", Assert.Single(blog.Posts).Title);

            context.ChangeTracker.Clear();
            var post = await context.Posts.SingleAsync();
            Assert.NotEqual(typeof(LazyPost), post.GetType());
            Assert.Equal("root", post.Blog!.Name);
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Sequence_backed_hilo_allocates_unique_blocks_across_contexts_and_rollbacks(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("hilo");
        var sequence = PromotedLiveSupport.Prefix("seq");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var options = PromotedLiveSupport.Options<HiLoContext>(settings, mode);
            await using var context = new HiLoContext(options, table, sequence);
            try
            {
                var script = context.Database.GenerateCreateScript();
                Assert.Contains("CREATE SEQUENCE", script, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(sequence, script, StringComparison.Ordinal);
                Assert.Contains(settings.Schema, script, StringComparison.Ordinal);
                await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

                context.Rows.AddRange(
                    new HiLoRow { Label = "a" },
                    new HiLoRow { Label = "b" },
                    new HiLoRow { Label = "c" },
                    new HiLoRow { Label = "d" });
                await context.SaveChangesAsync();
                Assert.Equal([1L, 2L, 3L, 4L], context.Rows.OrderBy(row => row.Id).Select(row => row.Id).ToArray());

                await using var left = new HiLoContext(options, table, sequence);
                await using var right = new HiLoContext(options, table, sequence);
                var leftRow = new HiLoRow { Label = "left" };
                var rightRow = new HiLoRow { Label = "right" };
                left.Rows.Add(leftRow);
                right.Rows.Add(rightRow);
                await Task.WhenAll(left.SaveChangesAsync(), right.SaveChangesAsync());
                Assert.NotEqual(leftRow.Id, rightRow.Id);
                Assert.True(leftRow.Id > 4 && rightRow.Id > 4);

                await using var rolledBack = new HiLoContext(options, table, sequence);
                await using (var transaction = await rolledBack.Database.BeginTransactionAsync())
                {
                    rolledBack.Rows.Add(new HiLoRow { Label = "rolled-back" });
                    await rolledBack.SaveChangesAsync();
                    await transaction.RollbackAsync();
                }
                rolledBack.ChangeTracker.Clear();
                rolledBack.Rows.Add(new HiLoRow { Label = "after-rollback" });
                await rolledBack.SaveChangesAsync();
                Assert.Equal(7, await context.Rows.CountAsync());
                Assert.Equal(7, await context.Rows.Select(row => row.Id).Distinct().CountAsync());
            }
            finally
            {
                var helper = context.GetService<ISqlGenerationHelper>();
#pragma warning disable EF1003 // Test-owned sequence identifier quoted by the provider helper.
                await context.Database.ExecuteSqlRawAsync(
                    "DROP SEQUENCE IF EXISTS " + helper.DelimitIdentifier(sequence, settings.Schema));
#pragma warning restore EF1003
            }
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Sequence_ddl_generates_and_executes_create_alter_restart_and_drop_in_scope(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var sequence = PromotedLiveSupport.Prefix("seqop");
        var options = PromotedLiveSupport.Options<EmptyContext>(settings, mode);
        await using var context = new EmptyContext(options);
        var generator = context.GetService<IMigrationsSqlGenerator>();
        var helper = context.GetService<ISqlGenerationHelper>();
        string NextValueSql()
        {
            var qualified = new System.Text.StringBuilder();
            helper.DelimitIdentifier(qualified, sequence, settings.Schema);
            var literal = qualified.ToString().Replace("'", "''", StringComparison.Ordinal);
            return "SELECT nextval('" + literal + "') AS " + helper.DelimitIdentifier("Value");
        }

        async Task<long> NextValueAsync()
            => await context.Database.SqlQueryRaw<long>(NextValueSql()).SingleAsync();

        async Task ExecuteAsync(MigrationOperation operation)
        {
            var commands = generator.Generate([operation]);
            Assert.NotEmpty(commands);
            Assert.Contains(settings.Schema, commands[0].CommandText, StringComparison.Ordinal);
            Assert.Contains(sequence, commands[0].CommandText, StringComparison.Ordinal);
            foreach (var command in commands)
            {
                await context.Database.ExecuteSqlRawAsync(command.CommandText);
            }
        }

        try
        {
            await ExecuteAsync(new CreateSequenceOperation
            {
                Name = sequence,
                ClrType = typeof(long),
                StartValue = 5,
                IncrementBy = 2,
                MinValue = 1,
                MaxValue = 100,
                IsCyclic = false
            });
            Assert.Equal(5, await NextValueAsync());
            Assert.Equal(7, await NextValueAsync());

            await ExecuteAsync(new AlterSequenceOperation
            {
                Name = sequence,
                IncrementBy = 3,
                MinValue = 1,
                MaxValue = 100,
                IsCyclic = false
            });
            Assert.Equal(10, await NextValueAsync());

            await ExecuteAsync(new RestartSequenceOperation { Name = sequence, StartValue = 20 });
            Assert.Equal(20, await NextValueAsync());
            Assert.Equal(23, await NextValueAsync());

            var mismatch = Assert.Throws<InvalidOperationException>(() =>
                generator.Generate([new CreateSequenceOperation
                {
                    Name = sequence + "bad",
                    Schema = "other_schema",
                    ClrType = typeof(long)
                }]));
            Assert.Contains("other_schema", mismatch.Message, StringComparison.Ordinal);

            await ExecuteAsync(new DropSequenceOperation { Name = sequence });
            await Assert.ThrowsAsync<KingbaseException>(() => NextValueAsync());
        }
        finally
        {
#pragma warning disable EF1003 // Test-owned sequence identifier quoted by the provider helper.
            await context.Database.ExecuteSqlRawAsync(
                "DROP SEQUENCE IF EXISTS " + helper.DelimitIdentifier(sequence, settings.Schema));
#pragma warning restore EF1003
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Reverse_engineering_reads_views_constraints_sequences_and_reports_expression_indexes(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var parent = PromotedLiveSupport.Prefix("revp");
        var child = PromotedLiveSupport.Prefix("revc");
        var view = PromotedLiveSupport.Prefix("revv");
        var sequence = PromotedLiveSupport.Prefix("revs");
        var filteredIndex = PromotedLiveSupport.Prefix("revif");
        var expressionIndex = PromotedLiveSupport.Prefix("revie");
        var pkName = PromotedLiveSupport.Prefix("pk");
        var uniqueName = PromotedLiveSupport.Prefix("uq");
        var checkName = PromotedLiveSupport.Prefix("ck");
        var fkName = PromotedLiveSupport.Prefix("fk");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [parent, child], async () =>
        {
            var options = PromotedLiveSupport.Options<EmptyContext>(settings, mode);
            await using var context = new EmptyContext(options);
            var helper = context.GetService<ISqlGenerationHelper>();
            string Q(string name) => helper.DelimitIdentifier(name, settings.Schema);
            string C(string name) => helper.DelimitIdentifier(name);
#pragma warning disable EF1002, EF1003 // Test-owned identifiers quoted with the provider helper.
            try
            {
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE TABLE " + Q(parent) + " ("
                    + C("Id") + " integer NOT NULL, "
                    + C("Code") + " character varying(20) NOT NULL, "
                    + C("Score") + " integer NOT NULL, "
                    + "CONSTRAINT " + helper.DelimitIdentifier(pkName) + " PRIMARY KEY (" + C("Id") + "), "
                    + "CONSTRAINT " + helper.DelimitIdentifier(uniqueName) + " UNIQUE (" + C("Code") + "), "
                    + "CONSTRAINT " + helper.DelimitIdentifier(checkName) + " CHECK (" + C("Score") + " >= 0))");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE TABLE " + Q(child) + " ("
                    + C("Id") + " integer NOT NULL, "
                    + C("ParentId") + " integer NOT NULL, "
                    + C("Label") + " character varying(30) NULL, "
                    + "CONSTRAINT " + helper.DelimitIdentifier(pkName + "_c") + " PRIMARY KEY (" + C("Id") + "), "
                    + "CONSTRAINT " + helper.DelimitIdentifier(fkName) + " FOREIGN KEY (" + C("ParentId") + ") REFERENCES "
                    + Q(parent) + " (" + C("Id") + ") ON UPDATE CASCADE ON DELETE RESTRICT)");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE INDEX " + helper.DelimitIdentifier(filteredIndex) + " ON " + Q(child)
                    + " (" + C("Label") + " DESC, " + C("Id") + " ASC) WHERE " + C("ParentId") + " > 0");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE INDEX " + helper.DelimitIdentifier(expressionIndex) + " ON " + Q(child)
                    + " ((lower(" + C("Label") + ")))");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE VIEW " + Q(view) + " AS SELECT " + C("Id") + ", " + C("Label")
                    + " FROM " + Q(child));
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE SEQUENCE " + Q(sequence) + " START WITH 5 INCREMENT BY 2 MINVALUE 1 MAXVALUE 100 NO CYCLE");

                using var connection = new KingbaseConnection(settings.ConnectionString);
                await connection.OpenAsync();
                var reporter = new TestOperationReporter();
                var factory = new KingbaseDatabaseModelFactory(reporter);
                var model = factory.Create(
                    connection,
                    new DatabaseModelFactoryOptions([parent, child, view], [settings.Schema]));

                var parentTable = Assert.Single(
                    model.Tables,
                    table => table.Name == parent && table is not DatabaseView);
                Assert.Equal(pkName, parentTable.PrimaryKey?.Name);
                Assert.Equal("Id", Assert.Single(parentTable.PrimaryKey!.Columns).Name);
                Assert.Equal(uniqueName, Assert.Single(parentTable.UniqueConstraints).Name);
                Assert.Equal("Code", Assert.Single(parentTable.UniqueConstraints[0].Columns).Name);
                Assert.Contains(parentTable.GetAnnotations(), annotation =>
                    annotation.Name.EndsWith("." + checkName, StringComparison.Ordinal));
                Assert.Contains(parentTable.GetAnnotations(), annotation =>
                    annotation.Name.EndsWith("." + checkName, StringComparison.Ordinal)
                    && Convert.ToString(annotation.Value, System.Globalization.CultureInfo.InvariantCulture)!.Contains("Score"));

                var childTable = Assert.Single(
                    model.Tables,
                    table => table.Name == child && table is not DatabaseView);
                var foreignKey = Assert.Single(childTable.ForeignKeys);
                Assert.Equal(fkName, foreignKey.Name);
                Assert.Equal(ReferentialAction.Restrict, foreignKey.OnDelete);
                Assert.Equal("Cascade", foreignKey["Kingbase:OnUpdate"]);

                var index = Assert.Single(childTable.Indexes, value => value.Name == filteredIndex);
                Assert.Contains("ParentId", index.Filter, StringComparison.Ordinal);
                Assert.Equal([true, false], index.IsDescending.ToArray());
                Assert.DoesNotContain(childTable.Indexes, value => value.Name == expressionIndex);
                Assert.Contains(reporter.Warnings, warning =>
                    warning.Contains(expressionIndex, StringComparison.Ordinal)
                    && warning.Contains("expression key", StringComparison.Ordinal));
                Assert.Contains(reporter.Warnings, warning =>
                    warning.Contains(checkName, StringComparison.Ordinal)
                    && warning.Contains("Check constraint", StringComparison.Ordinal));
                Assert.Contains(reporter.Warnings, warning =>
                    warning.Contains(fkName, StringComparison.Ordinal)
                    && warning.Contains("ON UPDATE", StringComparison.Ordinal));

                var viewModel = Assert.IsType<DatabaseView>(
                    Assert.Single(model.Tables, value => value.Name == view));
                Assert.Null(viewModel.PrimaryKey);
                Assert.Equal(["Id", "Label"], viewModel.Columns.Select(column => column.Name).ToArray());

                var sequenceModel = Assert.Single(model.Sequences, value => value.Name == sequence);
                Assert.Equal(settings.Schema, sequenceModel.Schema);
                Assert.Equal(5L, sequenceModel.StartValue);
                Assert.Equal(2, sequenceModel.IncrementBy);
                Assert.Equal(1L, sequenceModel.MinValue);
                Assert.Equal(100L, sequenceModel.MaxValue);
                Assert.False(sequenceModel.IsCyclic);
            }
            finally
            {
                await context.Database.ExecuteSqlRawAsync("DROP VIEW IF EXISTS " + Q(view));
                await context.Database.ExecuteSqlRawAsync("DROP SEQUENCE IF EXISTS " + Q(sequence));
            }
#pragma warning restore EF1002, EF1003
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Stored_procedure_output_parameter_and_result_column_roundtrip(KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var prefix = PromotedLiveSupport.Prefix("spout");
        var table = prefix + "t";
        var procedure = prefix + "fn";
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var options = PromotedLiveSupport.Options<StoredProcedureOutputContext>(
                settings, mode);
            await using var context = new StoredProcedureOutputContext(options, table, procedure, settings.Schema);
            var delimited = context.GetService<ISqlGenerationHelper>()
                .DelimitIdentifier(procedure, settings.Schema);
            var body = mode == KingbaseCompatibilityMode.MySql
                ? "BEGIN p_note := 'out-note'; p_total := p_counter * 2; END"
                : "SELECT CAST('out-note' AS text), $2 * 2";
            var language = mode == KingbaseCompatibilityMode.MySql ? "plpgsql" : "sql";
            var create = $"CREATE FUNCTION {delimited}(p_id integer, p_counter integer, OUT p_note text, OUT p_total integer) "
                + $"AS $$ {body} $$ LANGUAGE {language}";
            try
            {
                await context.Database.ExecuteSqlRawAsync(create);
                var row = new StoredProcedureOutputRow { Id = 7, Counter = 21 };
                context.Rows.Add(row);
                await context.SaveChangesAsync();
                Assert.Equal(42, row.Total);
                Assert.Equal("out-note", row.Note);
                context.ChangeTracker.Clear();
            }
            finally
            {
#pragma warning disable EF1003 // Generated test identifier is provider-quoted above.
                await context.Database.ExecuteSqlRawAsync("DROP FUNCTION IF EXISTS " + delimited
                    + "(integer, integer)");
#pragma warning restore EF1003
            }
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Stored_procedure_write_mappings_run_insert_update_delete_in_transaction(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("sproc");
        var insertProc = PromotedLiveSupport.Prefix("spi");
        var updateProc = PromotedLiveSupport.Prefix("spu");
        var deleteProc = PromotedLiveSupport.Prefix("spd");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var options = PromotedLiveSupport.Options<StoredProcedureContext>(
                settings,
                mode);
            await using var context = new StoredProcedureContext(
                options,
                table,
                insertProc,
                updateProc,
                deleteProc,
                settings.Schema);
            var helper = context.GetService<ISqlGenerationHelper>();
            string Q(string name) => helper.DelimitIdentifier(name, settings.Schema);
            string B(string name) => mode == KingbaseCompatibilityMode.SqlServer
                ? "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
                : helper.DelimitIdentifier(name);
            string BQ(string name) => B(settings.Schema) + "." + B(name);
            var idColumn = B("Id");
            var counterColumn = B("Counter");
#pragma warning disable EF1002, EF1003 // Test-owned identifiers quoted with the provider helper.
            try
            {
                await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE OR REPLACE PROCEDURE " + Q(insertProc)
                    + "(IN p_id integer, IN p_counter integer) LANGUAGE sql AS $$ INSERT INTO "
                    + BQ(table) + " (" + idColumn + ", " + counterColumn + ") VALUES (p_id, p_counter + 1) $$");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE OR REPLACE PROCEDURE " + Q(updateProc)
                    + "(IN p_id integer, IN p_counter integer) LANGUAGE sql AS $$ UPDATE "
                    + BQ(table) + " SET " + counterColumn + " = p_counter + 5 WHERE " + idColumn + " = p_id $$");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE OR REPLACE PROCEDURE " + Q(deleteProc)
                    + "(IN p_id integer) LANGUAGE sql AS $$ DELETE FROM "
                    + BQ(table) + " WHERE " + idColumn + " = p_id $$");

                var row = new StoredProcedureRow { Id = 1, Counter = 10 };
                context.Rows.Add(row);
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();
                var loaded = await context.Rows.SingleAsync();
                Assert.Equal(11, loaded.Counter);

                loaded.Counter = 20;
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();
                Assert.Equal(25, (await context.Rows.SingleAsync()).Counter);

                await using (var transaction = await context.Database.BeginTransactionAsync())
                {
                    context.Rows.Add(new StoredProcedureRow { Id = 2, Counter = 100 });
                    await context.SaveChangesAsync();
                    await transaction.RollbackAsync();
                }
                context.ChangeTracker.Clear();
                Assert.Equal(new[] { 1 }, await context.Rows.Select(value => value.Id).ToArrayAsync());

                context.Rows.Remove(await context.Rows.SingleAsync());
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();
                Assert.Equal(0, await context.Rows.CountAsync());
            }
            finally
            {
                await context.Database.ExecuteSqlRawAsync(
                    "DROP PROCEDURE IF EXISTS " + Q(insertProc) + "(integer, integer)");
                await context.Database.ExecuteSqlRawAsync(
                    "DROP PROCEDURE IF EXISTS " + Q(updateProc) + "(integer, integer)");
                await context.Database.ExecuteSqlRawAsync(
                    "DROP PROCEDURE IF EXISTS " + Q(deleteProc) + "(integer)");
            }
#pragma warning restore EF1002, EF1003
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Bulk_copy_text_copy_and_large_object_streaming_use_context_transaction_ownership(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("bulk");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var options = PromotedLiveSupport.Options<BulkContext>(settings, mode);
            await using var context = new BulkContext(options, table);
            await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
            var helper = context.GetService<ISqlGenerationHelper>();
            string Q(string name) => helper.DelimitIdentifier(name, settings.Schema);
            var idColumn = helper.DelimitIdentifier("Id");
            var nameColumn = helper.DelimitIdentifier("Name");
            var binaryTypes = new[] { KingbaseDbType.Integer, KingbaseDbType.Text };
            var copyIn = "COPY " + Q(table) + " (" + idColumn + ", " + nameColumn + ") FROM STDIN (FORMAT BINARY)";
            var copyOut = "COPY " + Q(table) + " (" + idColumn + ", " + nameColumn + ") TO STDOUT (FORMAT BINARY)";

            var imported = await context.KingbaseCopyImportAsync(
                copyIn,
                binaryTypes,
                [
                    new object?[] { 1, "alpha" },
                    new object?[] { 2, null }
                ]);
            Assert.Equal(2UL, imported);
            Assert.Equal(System.Data.ConnectionState.Closed, context.Database.GetDbConnection().State);
            var binaryRows = await context.KingbaseCopyExportAsync(copyOut, binaryTypes);
            Assert.Equal(2, binaryRows.Count);
            Assert.Equal(1, binaryRows[0][0]);
            Assert.Equal("alpha", binaryRows[0][1]);
            Assert.Equal(2, binaryRows[1][0]);
            Assert.True(binaryRows[1][1] is null or DBNull);

            var textIn = "COPY " + Q(table) + " (" + idColumn + ", " + nameColumn + ") FROM STDIN";
            var textOut = "COPY " + Q(table) + " (" + idColumn + ", " + nameColumn + ") TO STDOUT";
            var textImported = await context.KingbaseTextCopyImportAsync(
                textIn,
                "3\tgamma\n4\t\\N\n");
            Assert.Equal(2UL, textImported);
            var exportedText = await context.KingbaseTextCopyExportAsync(textOut);
            Assert.Contains("gamma", exportedText, StringComparison.Ordinal);
            Assert.Contains("\\N", exportedText, StringComparison.Ordinal);

            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                await context.KingbaseCopyImportAsync(
                    copyIn,
                    binaryTypes,
                    [new object?[] { 5, "rolled-back" }]);
                await transaction.RollbackAsync();
            }

            Assert.Equal(4, await context.Rows.CountAsync());
            Assert.Equal(0, await context.Rows.CountAsync(row => row.Name == "rolled-back"));

            var noTransaction = await Assert.ThrowsAsync<InvalidOperationException>(
                () => context.CreateKingbaseLargeObjectAsync());
            Assert.Contains("explicit local", noTransaction.Message, StringComparison.Ordinal);
            var payload = Encoding.UTF8.GetBytes(new string('x', 16 * 1024) + "-lob-end");
            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                var oid = await context.CreateKingbaseLargeObjectAsync();
                await using (var lease = await context.OpenKingbaseLargeObjectAsync(oid, FileAccess.ReadWrite))
                {
                    await lease.Stream.WriteAsync(payload);
                    await lease.Stream.FlushAsync();
                }

                await using (var lease = await context.OpenKingbaseLargeObjectAsync(oid, FileAccess.Read))
                await using (var buffer = new MemoryStream())
                {
                    await lease.Stream.CopyToAsync(buffer);
                    Assert.Equal(payload, buffer.ToArray());
                }

                await context.UnlinkKingbaseLargeObjectAsync(oid);
                await transaction.CommitAsync();
            }
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Db_functions_scalar_tvf_and_ef_functions_translate_and_execute(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("fnt");
        var scalarName = PromotedLiveSupport.Prefix("fns");
        var tvfName = PromotedLiveSupport.Prefix("fntv");
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var options = PromotedLiveSupport.Options<DbFunctionContext>(settings, mode);
            await using var context = new DbFunctionContext(
                options,
                table,
                scalarName,
                tvfName,
                settings.Schema);
            var helper = context.GetService<ISqlGenerationHelper>();
            string Q(string name) => helper.DelimitIdentifier(name, settings.Schema);
            string C(string name) => helper.DelimitIdentifier(name);
#pragma warning disable EF1002, EF1003 // Test-owned identifiers quoted with the provider helper.
            try
            {
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE TABLE " + Q(table) + " (" + C("Id") + " integer NOT NULL PRIMARY KEY, "
                    + C("Name") + " character varying(40) NULL)");
                await context.Database.ExecuteSqlRawAsync(
                    "INSERT INTO " + Q(table) + " (" + C("Id") + ", " + C("Name") + ") VALUES (1, 'alpha'), (2, NULL)");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE OR REPLACE FUNCTION " + Q(scalarName)
                    + "(a integer, b integer) RETURNS integer LANGUAGE sql AS 'SELECT CAST(a + b AS integer)'");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE OR REPLACE FUNCTION " + Q(tvfName)
                    + "(n integer) RETURNS TABLE (\"Id\" integer, \"Name\" text) LANGUAGE sql "
                    + "AS 'SELECT n AS \"Id\", CAST(n AS text) AS \"Name\"'");

                var scalar = await context.Rows
                    .Where(row => DbFunctionContext.AddNullable(row.Id, 1) == 2)
                    .ToListAsync();
                Assert.Equal([1], scalar.Select(row => row.Id).ToArray());
                var nulls = await context.Rows
                    .OrderBy(row => row.Id)
                    .Select(row => DbFunctionContext.AddNullable(row.Id, null))
                    .ToListAsync();
                Assert.Equal(2, nulls.Count);
                Assert.All(nulls, value => Assert.Null(value));

                var tvfRows = await context.Echo(7).Where(row => row.Name == "7").ToListAsync();
                var tvfRow = Assert.Single(tvfRows);
                Assert.Equal(7, tvfRow.Id);
                Assert.Equal("7", tvfRow.Name);

                var efFunctionsQuery = context.Rows
                    .OrderBy(row => row.Id)
                    .Select(row => new
                    {
                        row.Id,
                        Left = EF.Functions.KingbaseLeft(row.Name, 2),
                        Parts = EF.Functions.KingbaseSplitPart(row.Name, "l", 2),
                        Joined = EF.Functions.KingbaseConcatWs("-", row.Name, "tail")
                    });
                var sql = efFunctionsQuery.ToQueryString();
                Assert.Contains("left(", sql, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("split_part(", sql, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("concat_ws(", sql, StringComparison.OrdinalIgnoreCase);
                var values = await efFunctionsQuery.ToListAsync();
                Assert.Equal(2, values.Count);
                Assert.Equal("al", values[0].Left);
                Assert.Equal("pha", values[0].Parts);
                Assert.Equal("alpha-tail", values[0].Joined);
                Assert.Null(values[1].Left);
                Assert.Null(values[1].Parts);
                Assert.Equal("tail", values[1].Joined);

                var generatedDdl = context.Database.GenerateCreateScript();
                Assert.DoesNotContain(scalarName, generatedDdl, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(tvfName, generatedDdl, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                await context.Database.ExecuteSqlRawAsync(
                    "DROP FUNCTION IF EXISTS " + Q(scalarName) + "(integer, integer)");
                await context.Database.ExecuteSqlRawAsync(
                    "DROP FUNCTION IF EXISTS " + Q(tvfName) + "(integer)");
            }
#pragma warning restore EF1002, EF1003
        });
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Native_jsonb_array_enum_range_composite_and_domain_roundtrip_and_translate_queries(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var table = PromotedLiveSupport.Prefix("nat");
        var enumName = PromotedLiveSupport.Prefix("mood");
        var compositeName = PromotedLiveSupport.Prefix("comp");
        var domainName = PromotedLiveSupport.Prefix("pos");
        var schema = settings.Schema;
        string Q(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        string QT(string name) => Q(schema) + "." + Q(name);
        await PromotedLiveSupport.WithOwnedTables(settings, mode, [table], async () =>
        {
            var csb = new KingbaseDataSourceBuilder(settings.ConnectionString);
            csb.TypeMappings.AddEnum<NativeMood>(
                schema + "." + enumName,
                mood => mood == NativeMood.Sad ? "sad" : "happy",
                text => string.Equals(text, "sad", StringComparison.OrdinalIgnoreCase) ? NativeMood.Sad : NativeMood.Happy);
            csb.TypeMappings.AddComposite<NativeComposite>(schema + "." + compositeName);
            await using var dataSource = csb.Build();
            await using var connection = dataSource.CreateConnection();
            var options = new DbContextOptionsBuilder<NativeContext>()
                .UseKingbase(connection, mode)
                .EnableKingbaseSchemaManagement(schema)
                .IgnoreManyServiceProvidersWarning()
                .Options;
            await using var context = new NativeContext(
                options,
                table,
                schema,
                enumName,
                compositeName,
                domainName);
            var helper = context.GetService<ISqlGenerationHelper>();
            var tableQ = helper.DelimitIdentifier(table, schema);
#pragma warning disable EF1002, EF1003 // Test-owned native types quoted explicitly in the declared schema.
            try
            {
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE TYPE " + QT(enumName) + " AS ENUM ('sad', 'happy')");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE TYPE " + QT(compositeName) + " AS (\"A\" integer, \"B\" character varying(20))");
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE DOMAIN " + QT(domainName) + " AS integer CHECK (VALUE > 0)");
                await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();

                var ddl = context.Database.GenerateCreateScript();
                Assert.DoesNotContain("CREATE TYPE", ddl, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("CREATE DOMAIN", ddl, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("jsonb", ddl, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("int4range", ddl, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(QT(enumName), ddl, StringComparison.Ordinal);
                Assert.Contains(QT(compositeName), ddl, StringComparison.Ordinal);
                Assert.Contains(QT(domainName), ddl, StringComparison.Ordinal);
                Assert.Contains(mode == Mode.SqlServer ? "_int4" : "integer[]", ddl, StringComparison.Ordinal);

                var doc = "{\"name\":\"alpha\",\"n\":1}";
                var equivalentDoc = "{\"n\": 1, \"name\": \"alpha\"}";
                var tags = new[] { 1, 2, 3 };
                var span = KingbaseRange.Parse("[1,5)");
                var composite = new NativeComposite(7, "hello");
                var happy = NativeMood.Happy;
                var sad = NativeMood.Sad;
                var row = new NativeRow
                {
                    Id = 1,
                    Doc = doc,
                    Tags = tags,
                    Span = span,
                    Mood = happy,
                    Detail = composite,
                    Positive = 42
                };
                context.Rows.Add(row);
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();

                var loaded = await context.Rows.SingleAsync();
                using (var parsed = System.Text.Json.JsonDocument.Parse(loaded.Doc))
                {
                    Assert.Equal("alpha", parsed.RootElement.GetProperty("name").GetString());
                    Assert.Equal(1, parsed.RootElement.GetProperty("n").GetInt32());
                }

                Assert.Equal(tags, loaded.Tags);
                Assert.Equal(span, loaded.Span);
                Assert.Equal(happy, loaded.Mood);
                Assert.Equal(composite, loaded.Detail);
                Assert.Equal(42, loaded.Positive);

                Assert.Equal(1, await context.Rows.CountAsync(value => value.Doc == equivalentDoc));
                Assert.Equal(1, await context.Rows.CountAsync(value => value.Tags == tags));
                Assert.Equal(1, await context.Rows.CountAsync(value => value.Span == span));
                Assert.Equal(1, await context.Rows.CountAsync(value => value.Mood == happy));
                Assert.Equal(1, await context.Rows.CountAsync(value => value.Detail == composite));
                Assert.Equal(1, await context.Rows.CountAsync(value => value.Positive == 42));
                var query = context.Rows
                    .Where(value => value.Mood == happy && value.Positive == 42)
                    .Select(value => new { value.Id, value.Mood, value.Tags });
                Assert.Contains("WHERE", query.ToQueryString(), StringComparison.OrdinalIgnoreCase);
                var projected = await query.SingleAsync();
                Assert.Equal(1, projected.Id);
                Assert.Equal(tags, projected.Tags);

                var newSpan = KingbaseRange.Parse("[10,20)");
                var newComposite = new NativeComposite(9, "updated");
                loaded.Doc = "{\"name\":\"beta\"}";
                loaded.Tags = [4, 5];
                loaded.Span = newSpan;
                loaded.Mood = sad;
                loaded.Detail = newComposite;
                loaded.Positive = 77;
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();

                var updated = await context.Rows.SingleAsync();
                Assert.Equal([4, 5], updated.Tags);
                Assert.Equal(newSpan, updated.Span);
                Assert.Equal(sad, updated.Mood);
                Assert.Equal(newComposite, updated.Detail);
                Assert.Equal(77, updated.Positive);

                context.Rows.Remove(updated);
                await context.SaveChangesAsync();
                Assert.Equal(0, await context.Rows.CountAsync());
            }
            finally
            {
                await context.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS " + tableQ);
                await context.Database.ExecuteSqlRawAsync("DROP DOMAIN IF EXISTS " + QT(domainName));
                await context.Database.ExecuteSqlRawAsync("DROP TYPE IF EXISTS " + QT(compositeName));
                await context.Database.ExecuteSqlRawAsync("DROP TYPE IF EXISTS " + QT(enumName));
            }
#pragma warning restore EF1002, EF1003
        });
    }

    private sealed class NamedFilterContext(DbContextOptions<NamedFilterContext> options, string table) : DbContext(options)
    {
        public int Workspace { get; set; } = 1;

        public DbSet<NamedFilterRow> Rows => Set<NamedFilterRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<NamedFilterRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedNever();
            row.Property(value => value.Label).HasMaxLength(40).IsRequired();
            row.HasQueryFilter("Workspace", value => value.Workspace == Workspace);
            row.HasQueryFilter("Active", value => value.Active);
        }
    }

    private sealed class NamedFilterRow
    {
        public int Id { get; set; }
        public int Workspace { get; set; }
        public bool Active { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    private abstract class TptAsset
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class TptCar : TptAsset
    {
        public int Doors { get; set; }
    }

    private sealed class TptTruck : TptAsset
    {
        public int Capacity { get; set; }
    }

    private sealed class TptContext(DbContextOptions<TptContext> options, string prefix) : DbContext(options)
    {
        public DbSet<TptAsset> Assets => Set<TptAsset>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TptAsset>(asset =>
            {
                asset.ToTable(prefix + "base");
                asset.HasKey(value => value.Id);
                asset.Property(value => value.Id).ValueGeneratedNever();
                asset.Property(value => value.Name).HasMaxLength(40).IsRequired();
                asset.UseTptMappingStrategy();
            });
            modelBuilder.Entity<TptCar>().ToTable(prefix + "car");
            modelBuilder.Entity<TptTruck>().ToTable(prefix + "truck");
        }
    }

    private abstract class TpcShape
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class TpcCircle : TpcShape
    {
        public decimal Radius { get; set; }
    }

    private sealed class TpcSquare : TpcShape
    {
        public decimal Side { get; set; }
    }

    private sealed class TpcContext(DbContextOptions<TpcContext> options, string prefix) : DbContext(options)
    {
        public DbSet<TpcShape> Shapes => Set<TpcShape>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TpcShape>(shape =>
            {
                shape.HasKey(value => value.Id);
                shape.Property(value => value.Id).ValueGeneratedNever();
                shape.Property(value => value.Name).HasMaxLength(40).IsRequired();
                shape.UseTpcMappingStrategy();
            });
            modelBuilder.Entity<TpcCircle>().ToTable(prefix + "circle");
            modelBuilder.Entity<TpcSquare>().ToTable(prefix + "square");
        }
    }

    private sealed class SplitRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public string Extra { get; set; } = string.Empty;
    }

    private sealed class SplittingContext(DbContextOptions<SplittingContext> options, string prefix) : DbContext(options)
    {
        public DbSet<SplitRow> Rows => Set<SplitRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<SplitRow>(row =>
            {
                row.ToTable(prefix + "main");
                row.HasKey(value => value.Id);
                row.Property(value => value.Id).ValueGeneratedOnAdd();
                row.Property(value => value.Name).HasMaxLength(40).IsRequired();
                row.Property(value => value.Detail).HasMaxLength(40).IsRequired();
                row.Property(value => value.Extra).HasMaxLength(40).IsRequired();
                row.SplitToTable(prefix + "detail", table =>
                {
                    table.Property(value => value.Detail);
                    table.Property(value => value.Extra);
                });
            });
        }
    }

    private sealed class ViewSourceRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class KeylessSqlRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class KeylessSqlQueryContext(
        DbContextOptions<KeylessSqlQueryContext> options,
        string sourceTable,
        string schema) : DbContext(options)
    {
        public DbSet<ViewSourceRow> Sources => Set<ViewSourceRow>();

        public DbSet<KeylessSqlRow> SqlRows => Set<KeylessSqlRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var source = modelBuilder.Entity<ViewSourceRow>().ToTable(sourceTable);
            source.HasKey(row => row.Id);
            source.Property(row => row.Id).ValueGeneratedNever();
            source.Property(row => row.Name).HasMaxLength(40).IsRequired();
            var query = modelBuilder.Entity<KeylessSqlRow>()
                .HasNoKey()
                .ToTable("keyless_sql", table => table.ExcludeFromMigrations())
                .ToSqlQuery($"SELECT \"Id\", \"Name\" FROM \"{schema}\".\"{sourceTable}\"");
            query.Property(row => row.Name).HasMaxLength(40).IsRequired();
        }
    }

    private sealed class KeylessViewRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class KeylessViewContext(
        DbContextOptions<KeylessViewContext> options,
        string sourceTable,
        string viewName) : DbContext(options)
    {
        public DbSet<ViewSourceRow> Sources => Set<ViewSourceRow>();

        public DbSet<KeylessViewRow> ViewRows => Set<KeylessViewRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var source = modelBuilder.Entity<ViewSourceRow>().ToTable(sourceTable);
            source.HasKey(row => row.Id);
            source.Property(row => row.Id).ValueGeneratedNever();
            source.Property(row => row.Name).HasMaxLength(40).IsRequired();
            var view = modelBuilder.Entity<KeylessViewRow>().HasNoKey().ToView(viewName);
            view.Property(row => row.Name).HasMaxLength(40).IsRequired();
        }
    }

    private sealed class SeedingRow
    {
        public int Id { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    private sealed class SeedingContext(DbContextOptions<SeedingContext> options, string table) : DbContext(options)
    {
        public DbSet<SeedingRow> Rows => Set<SeedingRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<SeedingRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedNever();
            row.Property(value => value.Label).HasMaxLength(40).IsRequired();
        }
    }

    private sealed class SeedObserver
    {
        public int SyncCalls { get; set; }

        public int AsyncCalls { get; set; }

        public bool? LastSeededArgument { get; set; }
    }

    private sealed class AmbientRow
    {
        public int Id { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    private sealed class AmbientContext(DbContextOptions<AmbientContext> options, string table) : DbContext(options)
    {
        public DbSet<AmbientRow> Rows => Set<AmbientRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<AmbientRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedNever();
            row.Property(value => value.Label).HasMaxLength(40).IsRequired();
        }
    }

    private sealed class LazyContext(
        DbContextOptions<LazyContext> options,
        string blogsTable,
        string postsTable) : DbContext(options)
    {
        public DbSet<LazyBlog> Blogs => Set<LazyBlog>();

        public DbSet<LazyPost> Posts => Set<LazyPost>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var blog = modelBuilder.Entity<LazyBlog>().ToTable(blogsTable);
            blog.HasKey(value => value.Id);
            blog.Property(value => value.Id).ValueGeneratedNever();
            blog.Property(value => value.Name).HasMaxLength(40).IsRequired();
            var post = modelBuilder.Entity<LazyPost>().ToTable(postsTable);
            post.HasKey(value => value.Id);
            post.Property(value => value.Id).ValueGeneratedNever();
            post.Property(value => value.Title).HasMaxLength(40).IsRequired();
            post.HasOne(value => value.Blog).WithMany(value => value.Posts).HasForeignKey(value => value.BlogId);
        }
    }

    private sealed class HiLoRow
    {
        public long Id { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    private sealed class HiLoContext(
        DbContextOptions<HiLoContext> options,
        string table,
        string sequence) : DbContext(options)
    {
        public DbSet<HiLoRow> Rows => Set<HiLoRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<HiLoRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).UseKingbaseHiLo(sequence, blockSize: 3);
            row.Property(value => value.Label).HasMaxLength(40).IsRequired();
        }
    }

    private sealed class EmptyContext(DbContextOptions<EmptyContext> options) : DbContext(options);

    private sealed class StoredProcedureOutputRow
    {
        public int Id { get; set; }
        public int Counter { get; set; }
        public int Total { get; set; }
        public string? Note { get; set; }
    }

    private sealed class StoredProcedureOutputContext(
        DbContextOptions<StoredProcedureOutputContext> options,
        string table,
        string procedure,
        string schema) : DbContext(options)
    {
        public DbSet<StoredProcedureOutputRow> Rows => Set<StoredProcedureOutputRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<StoredProcedureOutputRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedNever();
            row.Property(value => value.Counter).IsRequired();
            row.Property(value => value.Total).ValueGeneratedOnAdd();
            row.Property(value => value.Note).HasMaxLength(40).ValueGeneratedOnAdd();
            row.InsertUsingStoredProcedure(procedure, schema, builder => builder
                .HasParameter(value => value.Id, parameter => parameter.HasName("p_id"))
                .HasParameter(value => value.Counter, parameter => parameter.HasName("p_counter"))
                .HasParameter(value => value.Total, parameter => parameter
                    .HasName("p_total").IsOutput())
                .HasResultColumn(value => value.Note, result => result.HasName("p_note")));
        }
    }

    private sealed class StoredProcedureRow
    {
        public int Id { get; set; }
        public int Counter { get; set; }
    }

    private sealed class BulkRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class BulkContext(DbContextOptions<BulkContext> options, string table) : DbContext(options)
    {
        public DbSet<BulkRow> Rows => Set<BulkRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<BulkRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedNever();
        }
    }

    private sealed class DbFunctionRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class DbFunctionTvfRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class DbFunctionContext(
        DbContextOptions<DbFunctionContext> options,
        string table,
        string scalarName,
        string tvfName,
        string schema) : DbContext(options)
    {
        public DbSet<DbFunctionRow> Rows => Set<DbFunctionRow>();

        public static int? AddNullable(int? left, int? right) => throw new NotSupportedException();

        public IQueryable<DbFunctionTvfRow> Echo(int value) => FromExpression(() => Echo(value));

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<DbFunctionRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedNever();
            row.Property(value => value.Name).HasMaxLength(40);
            modelBuilder.Entity<DbFunctionTvfRow>().HasNoKey();
            modelBuilder.HasDbFunction(typeof(DbFunctionContext).GetMethod(
                    nameof(AddNullable),
                    BindingFlags.Public | BindingFlags.Static)!)
                .HasName(scalarName)
                .HasSchema(schema);
            modelBuilder.HasDbFunction(typeof(DbFunctionContext).GetMethod(
                    nameof(Echo),
                    BindingFlags.Public | BindingFlags.Instance)!)
                .HasName(tvfName)
                .HasSchema(schema);
        }
    }

    private enum NativeMood
    {
        Sad,
        Happy
    }

    private sealed record NativeComposite(int A, string B);

    private sealed class NativeRow
    {
        public int Id { get; set; }
        public string Doc { get; set; } = string.Empty;
        public int[] Tags { get; set; } = [];
        public KingbaseRange Span { get; set; }
        public NativeMood Mood { get; set; }
        public NativeComposite Detail { get; set; } = null!;
        public int Positive { get; set; }
    }

    private sealed class NativeContext(
        DbContextOptions<NativeContext> options,
        string table,
        string schema,
        string enumName,
        string compositeName,
        string domainName) : DbContext(options)
    {
        public DbSet<NativeRow> Rows => Set<NativeRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<NativeRow>().ToTable(table, schema);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedNever();
            row.Property(value => value.Doc).HasColumnType("jsonb").IsRequired();
            row.Property(value => value.Tags).HasColumnType("integer[]").IsRequired();
            row.Property(value => value.Span).HasColumnType("int4range").IsRequired();
            row.Property(value => value.Mood).UseKingbaseEnum<NativeMood>(enumName, schema).IsRequired();
            row.Property(value => value.Detail).UseKingbaseComposite<NativeComposite>(compositeName, schema).IsRequired();
            row.Property(value => value.Positive).UseKingbaseDomain<int>(domainName, schema).IsRequired();
        }
    }

    private sealed class StoredProcedureContext(
        DbContextOptions<StoredProcedureContext> options,
        string table,
        string insertProcedure,
        string updateProcedure,
        string deleteProcedure,
        string schema) : DbContext(options)
    {
        public DbSet<StoredProcedureRow> Rows => Set<StoredProcedureRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<StoredProcedureRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedNever();
            row.Property(value => value.Counter).IsRequired();
            row.InsertUsingStoredProcedure(insertProcedure, schema, builder => builder
                .HasParameter("Id", parameter => parameter.HasName("p_id"))
                .HasParameter("Counter", parameter => parameter.HasName("p_counter")))
                .UpdateUsingStoredProcedure(updateProcedure, schema, builder => builder
                    .HasOriginalValueParameter("Id", parameter => parameter.HasName("p_id"))
                    .HasParameter("Counter", parameter => parameter.HasName("p_counter")))
                .DeleteUsingStoredProcedure(deleteProcedure, schema, builder => builder
                    .HasOriginalValueParameter("Id", parameter => parameter.HasName("p_id")));
        }
    }

    private sealed class TestOperationReporter : IOperationReporter
    {
        public List<string> Warnings { get; } = [];

        public void WriteError(string message) => throw new InvalidOperationException(message);

        public void WriteWarning(string message) => Warnings.Add(message);

        public void WriteInformation(string message)
        {
        }

        public void WriteVerbose(string message)
        {
        }
    }

    private sealed class BatchRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool Active { get; set; }
        public int Version { get; set; }
    }

    private sealed class BatchContext(DbContextOptions<BatchContext> options, string table) : DbContext(options)
    {
        public DbSet<BatchRow> Rows => Set<BatchRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var row = modelBuilder.Entity<BatchRow>().ToTable(table);
            row.HasKey(value => value.Id);
            row.Property(value => value.Id).ValueGeneratedOnAdd();
            row.Property(value => value.Name).HasMaxLength(60).IsRequired();
            row.Property(value => value.Active).HasDefaultValue(true).HasSentinel(false);
            row.Property(value => value.Version).ValueGeneratedNever().IsConcurrencyToken();
        }
    }

    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int ReaderCommands { get; private set; }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            ReaderCommands++;
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ReaderCommands++;
            return new ValueTask<InterceptionResult<DbDataReader>>(result);
        }
    }

    private sealed class StubDbException(string sqlState) : DbException("simulated SQLSTATE")
    {
        public override string? SqlState { get; } = sqlState;
    }

    private sealed class RetryCommandInterceptor : DbCommandInterceptor
    {
        private string _sqlState = string.Empty;

        public int Attempts { get; private set; }

        private int RemainingFailures { get; set; }

        public void Arm(string sqlState, int failures)
        {
            _sqlState = sqlState;
            RemainingFailures = failures;
            Attempts = 0;
        }

        private void FailIfArmed()
        {
            Attempts++;
            if (RemainingFailures > 0)
            {
                RemainingFailures--;
                throw new StubDbException(_sqlState);
            }
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            FailIfArmed();
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            FailIfArmed();
            return new ValueTask<InterceptionResult<DbDataReader>>(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            FailIfArmed();
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            FailIfArmed();
            return new ValueTask<InterceptionResult<int>>(result);
        }
    }

    private sealed class CommitFailureInterceptor : DbTransactionInterceptor
    {
        private string _sqlState = string.Empty;

        private int _remainingFailures;

        public int CommitAttempts { get; private set; }

        public void Arm(string sqlState, int failures)
        {
            _sqlState = sqlState;
            _remainingFailures = failures;
            CommitAttempts = 0;
        }

        private void FailIfArmed()
        {
            CommitAttempts++;
            if (_remainingFailures > 0)
            {
                _remainingFailures--;
                throw new StubDbException(_sqlState);
            }
        }

        public override InterceptionResult TransactionCommitting(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result)
        {
            FailIfArmed();
            return result;
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            FailIfArmed();
            return new ValueTask<InterceptionResult>(result);
        }
    }
}

public class LazyBlog
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public virtual ICollection<LazyPost> Posts { get; set; } = new List<LazyPost>();
}

public class LazyPost
{
    public int Id { get; set; }
    public int BlogId { get; set; }
    public string Title { get; set; } = string.Empty;
    public virtual LazyBlog? Blog { get; set; }
}
