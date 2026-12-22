using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public bool Active { get; set; }
    public decimal Amount { get; set; }
    public decimal? ComputedTotal { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid Uid { get; set; }
    public byte[] Payload { get; set; } = [];
    public ulong Count { get; set; }
    public DateOnly Day { get; set; }
    public TimeOnly Time { get; set; }
    public TimeSpan Duration { get; set; }
    public int Version { get; set; }
    public sbyte? SByteValue { get; set; }
    public byte? ByteValue { get; set; }
    public short? ShortValue { get; set; }
    public ushort? UShortValue { get; set; }
    public uint? UIntValue { get; set; }
    public float? FloatValue { get; set; }
    public double? DoubleValue { get; set; }
    public LiveStatus StatusNumeric { get; set; }
    public LiveStatus StatusText { get; set; }
    public DateTime? TimestampPrecision0 { get; set; }
    public DateTime? TimestampPrecision3 { get; set; }
    public TimeOnly? TimePrecision0 { get; set; }
    public TimeOnly? TimePrecision3 { get; set; }
    public DateTimeOffset? OffsetPrecision3 { get; set; }
    public TimeSpan? DurationPrecision3 { get; set; }
}

public enum LiveStatus
{
    Pending,
    Active,
    Suspended
}

public sealed class LiveContext : DbContext
{
    private readonly string _tableName;
    private readonly string _schema;
    private readonly KingbaseCompatibilityMode _mode;
    private readonly bool _applyFilter;

    public LiveContext(
        DbContextOptions<LiveContext> options,
        string tableName,
        string schema,
        KingbaseCompatibilityMode mode,
        bool applyFilter = false)
        : base(options)
    {
        _tableName = tableName;
        _schema = schema;
        _mode = mode;
        _applyFilter = applyFilter;
    }

    public DbSet<LiveEntity> Entities => Set<LiveEntity>();
    public string TableName => _tableName;
    public string Schema => _schema;
    public KingbaseCompatibilityMode Mode => _mode;
    public bool ApplyFilter => _applyFilter;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LiveEntity>(entity =>
        {
            entity.ToTable(_tableName);
            entity.HasKey(value => value.Id);
            entity.Property(value => value.Id).ValueGeneratedOnAdd();
            entity.Property(value => value.Name).HasMaxLength(100).IsRequired();
            entity.Property(value => value.Code).HasMaxLength(10).IsFixedLength();
            entity.Property(value => value.Active).HasDefaultValue(true).HasSentinel(false);
            entity.Property(value => value.Amount).HasPrecision(18, 2);
            if (_mode != KingbaseCompatibilityMode.SqlServer)
            {
                var computedSql = _mode == KingbaseCompatibilityMode.MySql
                    ? "`Amount` * 2"
                    : "\"Amount\" * 2";
                entity.Property(value => value.ComputedTotal).HasComputedColumnSql(computedSql, stored: true);
            }
            entity.Property(value => value.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(value => value.Uid).ValueGeneratedNever();
            entity.Property(value => value.Version).ValueGeneratedNever().IsConcurrencyToken();
            entity.Property(value => value.StatusNumeric).HasConversion<int>();
            entity.Property(value => value.StatusText).HasConversion<string>().HasMaxLength(16);
            entity.Property(value => value.TimestampPrecision0).HasPrecision(0);
            entity.Property(value => value.TimestampPrecision3).HasPrecision(3);
            entity.Property(value => value.TimePrecision0).HasPrecision(0);
            entity.Property(value => value.TimePrecision3).HasPrecision(3);
            entity.Property(value => value.OffsetPrecision3).HasPrecision(3);
            entity.Property(value => value.DurationPrecision3).HasPrecision(3);
            if (_applyFilter)
            {
                entity.HasQueryFilter(value => value.Name != "hidden");
            }
        });
    }

    public async Task CreateAsync()
    {
        if (!await Database.EnsureCreatedAsync())
        {
            throw new InvalidOperationException("EnsureCreated did not create the unique live-test table.");
        }
    }

    public async Task CleanupAsync()
    {
        var table = _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle =>
                $"\"{_schema.Replace("\"", "\"\"")}\".\"{_tableName.Replace("\"", "\"\"")}\"",
            KingbaseCompatibilityMode.MySql =>
                $"`{_schema.Replace("`", "``")}`.`{_tableName.Replace("`", "``")}`",
            KingbaseCompatibilityMode.SqlServer =>
                $"[{_schema.Replace("]", "]]")}].[{_tableName.Replace("]", "]]")}]",
            _ => throw new ArgumentOutOfRangeException()
        };
        try
        {
#pragma warning disable EF1003 // The table identifier is generated and provider-quoted; no user input is concatenated.
            await Database.ExecuteSqlRawAsync("DROP TABLE " + table);
#pragma warning restore EF1003
        }
        catch
        {
            // Cleanup is best-effort after an assertion; the unique table belongs only to this run.
        }
    }
}

public sealed class LiveModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is LiveContext live
            ? (context.GetType(), live.TableName, live.Schema, live.Mode, live.ApplyFilter, designTime)
            : (context.GetType(), designTime);
}

public static class LiveTestSupport
{
    public static string ModeName(KingbaseCompatibilityMode mode)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => "PostgreSql",
            KingbaseCompatibilityMode.Oracle => "Oracle",
            KingbaseCompatibilityMode.MySql => "MySql",
            KingbaseCompatibilityMode.SqlServer => "SqlServer",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

    public static LiveSettings GetSettings(KingbaseCompatibilityMode mode)
    {
        if (Environment.GetEnvironmentVariable("KINGBASE_RUN_LIVE_TESTS") != "1")
        {
            throw new InvalidOperationException("Live tests are not enabled.");
        }

        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<LiveEntity>(optional: false)
            .Build();
        var modeName = ModeName(mode);
        var connectionString = configuration[$"ConnectionStrings:Kingbase{modeName}"]
            ?? throw new InvalidOperationException($"Missing User Secrets key ConnectionStrings:Kingbase{modeName}.");
        var builder = new KingbaseConnectionStringBuilder(connectionString);
        if (builder.CompatibilityMode == KingbaseConnector.KingbaseCompatibilityMode.Auto)
        {
            throw new InvalidOperationException($"ConnectionStrings:Kingbase{modeName} must contain an explicit matching Compatibility Mode.");
        }

        var schema = configuration[$"Kingbase:Schema:{modeName}"]
            ?? configuration["Kingbase:Schema"]
            ?? throw new InvalidOperationException("Missing User Secrets key Kingbase:Schema (or Kingbase:Schema:<Mode>).");
        return new LiveSettings(connectionString, schema);
    }

    public static (LiveContext Context, string TableName) CreateContext(
        KingbaseCompatibilityMode mode,
        bool applyFilter = false)
    {
        var settings = GetSettings(mode);
        var tableName = "L_" + Guid.NewGuid().ToString("N")[..16];
        return (CreateContext(mode, tableName, settings, applyFilter), tableName);
    }

    public static LiveContext CreateContext(
        KingbaseCompatibilityMode mode,
        string tableName,
        LiveSettings settings,
        bool applyFilter = false)
    {
        var options = new DbContextOptionsBuilder<LiveContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        if (Environment.GetEnvironmentVariable("KINGBASE_LIVE_SQL_LOG") is { Length: > 0 } logPath)
        {
            options = (DbContextOptions<LiveContext>)new DbContextOptionsBuilder<LiveContext>(options)
                .LogTo(message => System.IO.File.AppendAllText(logPath, $"[{mode}] {message}{Environment.NewLine}"))
                .Options;
        }

        return new LiveContext(options, tableName, settings.Schema, mode, applyFilter);
    }
}

internal static class LiveOptionsExtensions
{
    // Live tests intentionally create isolated interceptors/loggers/fixtures per scenario;
    // this EF test-harness warning is unrelated to provider behavior under test.
    public static DbContextOptionsBuilder<TContext> IgnoreManyServiceProvidersWarning<TContext>(
        this DbContextOptionsBuilder<TContext> builder)
        where TContext : DbContext
        => builder.ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning));
}

public sealed record LiveSettings(string ConnectionString, string Schema);
