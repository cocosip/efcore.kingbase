using System.Data;
using System.Data.Common;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveSchemaGuardTests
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
    public async Task EnsureCreated_creates_seeded_model_without_connection_and_EnsureDeleted_rejects(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tableName = "LS" + suffix;
        var options = CreateOptions(settings, mode);
        await using var context = new SchemaGuardContext(
            options,
            settings.Schema,
            mode,
            tableName,
            settings.Schema,
            seed: true);
        try
        {
            var firstScript = context.Database.GenerateCreateScript();
            var secondScript = context.Database.GenerateCreateScript();
            Assert.Equal(firstScript, secondScript);
            Assert.Contains("CREATE TABLE", firstScript, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("INSERT", firstScript, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("seed-value", firstScript, StringComparison.Ordinal);
            foreach (var forbidden in new[]
            {
                "CREATE DATABASE", "DROP DATABASE", "CREATE SCHEMA", "DROP SCHEMA", "CREATE USER", "DROP USER"
            })
            {
                Assert.DoesNotContain(forbidden, firstScript, StringComparison.OrdinalIgnoreCase);
            }

            Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);
            Assert.True(await context.Database.EnsureCreatedAsync());
            Assert.Equal(
                ["seed-value", "seed-two"],
                await context.Rows.AsNoTracking().OrderBy(row => row.Id).Select(row => row.Name).ToListAsync());
            Assert.Throws<NotSupportedException>(() => context.Database.EnsureDeleted());
            await Assert.ThrowsAsync<NotSupportedException>(() => context.Database.EnsureDeletedAsync());

            context.Rows.Add(new SchemaGuardRow { Id = 100, Name = "added" });
            await context.SaveChangesAsync();
            Assert.Equal(3, await context.Rows.CountAsync());
            context.Rows.Remove(await context.Rows.SingleAsync(row => row.Id == 100));
            await context.SaveChangesAsync();
            Assert.Equal(2, await context.Rows.CountAsync());
            Assert.Throws<NotSupportedException>(() => context.Database.EnsureDeleted());
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Mismatched_session_foreign_model_and_network_failure_fail_before_ddl(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tableName = "LG" + suffix;

        var mismatchBuilder = new KingbaseConnectionStringBuilder(settings.ConnectionString)
        {
            SearchPath = "pg_catalog"
        };
        var mismatchOptions = CreateOptions(mismatchBuilder.ConnectionString, mode);
        await using (var mismatchContext = new SchemaGuardContext(
            mismatchOptions,
            settings.Schema,
            mode,
            tableName,
            settings.Schema,
            seed: false))
        {
            try
            {
                var creator = mismatchContext.GetService<IRelationalDatabaseCreator>();
                var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => creator.CreateTablesAsync());
                Assert.Contains("current schema", exception.Message, StringComparison.OrdinalIgnoreCase);
                Assert.False(await creator.HasTablesAsync());

                var syncException = Assert.Throws<InvalidOperationException>(() => creator.CreateTables());
                Assert.Contains("current schema", syncException.Message, StringComparison.OrdinalIgnoreCase);
                Assert.False(await creator.HasTablesAsync());
            }
            finally
            {
                await mismatchContext.CleanupAsync();
            }
        }

        var foreignSchema = "other_" + suffix;
        var foreignTable = "LF" + suffix;
        var foreignOptions = CreateOptions(settings.ConnectionString, mode);
        await using (var foreignContext = new SchemaGuardContext(
            foreignOptions,
            settings.Schema,
            mode,
            foreignTable,
            foreignSchema,
            seed: false))
        {
            var creator = foreignContext.GetService<IRelationalDatabaseCreator>();
            var scriptException = Assert.Throws<InvalidOperationException>(
                () => foreignContext.Database.GenerateCreateScript());
            Assert.Contains(foreignSchema, scriptException.Message, StringComparison.OrdinalIgnoreCase);
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => creator.CreateTablesAsync());
            Assert.Contains(foreignSchema, exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(await creator.HasTablesAsync());
        }

        var networkBuilder = new KingbaseConnectionStringBuilder(settings.ConnectionString)
        {
            Host = "127.0.0.1",
            Port = 1,
            Timeout = 1,
            Pooling = false
        };
        var networkOptions = CreateOptions(networkBuilder.ConnectionString, mode);
        await using var networkContext = new SchemaGuardContext(
            networkOptions,
            settings.Schema,
            mode,
            "LN" + suffix,
            settings.Schema,
            seed: false);
        var networkException = await Assert.ThrowsAnyAsync<Exception>(
            () => networkContext.Database.EnsureCreatedAsync());
        Assert.True(
            Contains<KingbaseConnector.KingbaseException>(networkException)
                || Contains<System.Net.Sockets.SocketException>(networkException)
                || Contains<TimeoutException>(networkException),
            $"Expected a driver/network failure, got: {networkException}");
        Assert.DoesNotContain("schema absent", networkException.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Custom_history_schema_outside_scope_fails_before_connection_or_ddl(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var foreignSchema = "history_" + suffix;
        var builder = new DbContextOptionsBuilder<LiveContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning();
        var relational = Assert.Single(
            builder.Options.Extensions.OfType<RelationalOptionsExtension>());
        var customHistory = relational
            .WithMigrationsHistoryTableName("CustomHistory")
            .WithMigrationsHistoryTableSchema(foreignSchema);
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(customHistory);
        await using var context = new LiveContext(
            builder.Options,
            "LH" + suffix,
            settings.Schema,
            mode);
        var history = context.GetService<IHistoryRepository>();

        var scriptException = Assert.Throws<InvalidOperationException>(() => history.GetCreateScript());
        Assert.Contains(foreignSchema, scriptException.Message, StringComparison.OrdinalIgnoreCase);
        var existsException = await Assert.ThrowsAsync<InvalidOperationException>(() => history.ExistsAsync());
        Assert.Contains(foreignSchema, existsException.Message, StringComparison.OrdinalIgnoreCase);
        var lockException = await Assert.ThrowsAsync<InvalidOperationException>(
            () => history.AcquireDatabaseLockAsync());
        Assert.Contains(foreignSchema, lockException.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);
        var creator = context.GetService<IRelationalDatabaseCreator>();
        Assert.False(await creator.HasTablesAsync());
    }

    private static DbContextOptions<SchemaGuardContext> CreateOptions(
        LiveSettings settings,
        KingbaseCompatibilityMode mode)
        => new DbContextOptionsBuilder<SchemaGuardContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, SchemaGuardModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;

    private static DbContextOptions<SchemaGuardContext> CreateOptions(
        string connectionString,
        KingbaseCompatibilityMode mode)
    {
        var settings = new LiveSettings(connectionString, GetCurrentSchema(mode));
        return new DbContextOptionsBuilder<SchemaGuardContext>()
            .UseKingbase(connectionString, mode)
            .EnableKingbaseSchemaManagement(GetCurrentSchema(mode))
            .ReplaceService<IModelCacheKeyFactory, SchemaGuardModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
    }

    private static string GetCurrentSchema(KingbaseCompatibilityMode mode)
        => LiveTestSupport.GetSettings(mode).Schema;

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

public sealed class SchemaGuardRow
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class SchemaGuardContext : DbContext
{
    private readonly string _schema;
    private readonly KingbaseCompatibilityMode _mode;
    private readonly string _modelSchema;
    private readonly bool _seed;

    public SchemaGuardContext(
        DbContextOptions<SchemaGuardContext> options,
        string schema,
        KingbaseCompatibilityMode mode,
        string tableName,
        string modelSchema,
        bool seed)
        : base(options)
    {
        _schema = schema;
        _mode = mode;
        TableName = tableName;
        _modelSchema = modelSchema;
        _seed = seed;
    }

    public DbSet<SchemaGuardRow> Rows => Set<SchemaGuardRow>();
    public string TableName { get; }
    public string ModelSchema => _modelSchema;
    public bool Seed => _seed;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<SchemaGuardRow>(entity =>
        {
            entity.ToTable(TableName, _modelSchema);
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.Name).HasMaxLength(50).IsRequired();
            if (_seed)
            {
                entity.HasData(
                    new SchemaGuardRow { Id = 7, Name = "seed-value" },
                    new SchemaGuardRow { Id = 9, Name = "seed-two" });
            }
        });

    public async Task CleanupAsync()
    {
        if (!string.Equals(_modelSchema, _schema, StringComparison.Ordinal))
        {
            return;
        }

        var table = _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                $"\"{_schema.Replace("\"", "\"\"", StringComparison.Ordinal)}\".\"{TableName.Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
            KingbaseCompatibilityMode.MySql =>
                $"`{_schema.Replace("`", "``", StringComparison.Ordinal)}`.`{TableName.Replace("`", "``", StringComparison.Ordinal)}`",
            KingbaseCompatibilityMode.SqlServer =>
                $"[{_schema.Replace("]", "]]", StringComparison.Ordinal)}].[{TableName.Replace("]", "]]", StringComparison.Ordinal)}]",
            _ => throw new ArgumentOutOfRangeException()
        };
        try
        {
#pragma warning disable EF1003 // Identifiers are test-generated and provider-quoted.
            await Database.ExecuteSqlRawAsync("DROP TABLE " + table);
#pragma warning restore EF1003
        }
        catch
        {
            // Best-effort cleanup of this test's unique table after a failed assertion.
        }
    }
}

public sealed class SchemaGuardModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is SchemaGuardContext guard
            ? (context.GetType(), guard.TableName, guard.ModelSchema, guard.Seed, designTime)
            : (context.GetType(), designTime);
}
