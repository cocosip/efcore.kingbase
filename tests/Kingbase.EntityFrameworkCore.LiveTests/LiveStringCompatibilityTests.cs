using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveStringCompatibilityTests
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
    public async Task String_equality_and_trailing_spaces_follow_dotnet_semantics(KingbaseCompatibilityMode mode)
    {
        var (context, _) = LiveTestSupport.CreateContext(mode);
        await using var _ = context;
        await context.CreateAsync();
        try
        {
            var names = new[] { "a", "a ", "a  ", "   ", "b" };
            foreach (var name in names)
            {
                context.Entities.Add(NewEntity(name));
            }
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();

            Assert.Equal(
                ["a"],
                await context.Entities.Where(entity => entity.Name == "a")
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                ["a "],
                await context.Entities.Where(entity => entity.Name == "a ")
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                ["a  "],
                await context.Entities.Where(entity => entity.Name == "a  ")
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                ["a ", "a  ", "   ", "b"],
                await context.Entities.Where(entity => entity.Name != "a")
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());

            var projected = await context.Entities.AsNoTracking().OrderBy(entity => entity.Id)
                .Select(entity => new { entity.Name, entity.Name.Length })
                .ToListAsync();
            Assert.Equal(names, projected.Select(item => item.Name));
            Assert.Equal([1, 2, 3, 3, 1], projected.Select(item => item.Length));

            Assert.Equal(
                ["a ", "a  "],
                await context.Entities.Where(entity => entity.Name.StartsWith("a "))
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                ["a "],
                await context.Entities.Where(entity => entity.Name.EndsWith("a "))
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                ["a ", "a  "],
                await context.Entities.Where(entity => entity.Name.Contains("a "))
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            Assert.Equal(
                ["a ", "a  "],
                await context.Entities.Where(entity => entity.Name.IndexOf("a ") == 0)
                    .OrderBy(entity => entity.Id).Select(entity => entity.Name).ToListAsync());
            Assert.Empty(await context.Entities.Where(entity => string.IsNullOrEmpty(entity.Name)).ToListAsync());

            if (mode != KingbaseCompatibilityMode.Oracle)
            {
                Assert.Equal(
                    ["a", "x", "x ", "   ", "b"],
                    await context.Entities.OrderBy(entity => entity.Id)
                        .Select(entity => entity.Name.Replace("a ", "x")).ToListAsync());
            }
        }
        finally
        {
            await context.CleanupAsync();
        }
    }

    [LiveFact]
    public async Task SqlServer_computed_column_model_is_rejected_before_any_ddl()
    {
        var mode = KingbaseCompatibilityMode.SqlServer;
        var settings = LiveTestSupport.GetSettings(mode);
        var tableName = "LC" + Guid.NewGuid().ToString("N")[..12];
        var options = new DbContextOptionsBuilder<ComputedProfileContext>()
            .UseKingbase(settings.ConnectionString, mode)
            .EnableKingbaseSchemaManagement(settings.Schema)
            .ReplaceService<IModelCacheKeyFactory, ComputedProfileModelCacheKeyFactory>()
            .IgnoreManyServiceProvidersWarning()
            .Options;
        await using var context = new ComputedProfileContext(options, settings.Schema, mode, tableName);

        var scriptException = Assert.Throws<NotSupportedException>(
            () => context.Database.GenerateCreateScript());
        Assert.Contains("Computed columns are not supported", scriptException.Message, StringComparison.Ordinal);
        var createdException = await Assert.ThrowsAsync<NotSupportedException>(
            () => context.Database.EnsureCreatedAsync());
        Assert.Contains("Computed columns are not supported", createdException.Message, StringComparison.Ordinal);
        var creator = context.GetService<IRelationalDatabaseCreator>();
        Assert.False(await creator.HasTablesAsync());
    }

    private static LiveEntity NewEntity(string name)
        => new()
        {
            Name = name,
            Active = true,
            Amount = 1.00m,
            CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            Uid = Guid.NewGuid(),
            Payload = [1, 2, 3],
            Count = 1,
            Day = new DateOnly(2024, 1, 1),
            Time = new TimeOnly(1, 1, 1),
            Duration = TimeSpan.FromSeconds(1),
            Version = 1,
            StatusNumeric = LiveStatus.Active,
            StatusText = LiveStatus.Active
        };
}

public sealed class ComputedProfileRow
{
    public int Id { get; set; }
    public decimal Amount { get; set; }
    public decimal? ComputedTotal { get; set; }
}

public sealed class ComputedProfileContext : DbContext
{
    private readonly string _schema;
    private readonly KingbaseCompatibilityMode _mode;
    private readonly string _tableName;

    public ComputedProfileContext(
        DbContextOptions<ComputedProfileContext> options,
        string schema,
        KingbaseCompatibilityMode mode,
        string tableName)
        : base(options)
    {
        _schema = schema;
        _mode = mode;
        _tableName = tableName;
    }

    public DbSet<ComputedProfileRow> Rows => Set<ComputedProfileRow>();
    public string TableName => _tableName;
    public string Schema => _schema;
    public KingbaseCompatibilityMode Mode => _mode;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<ComputedProfileRow>(entity =>
        {
            entity.ToTable(_tableName);
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedOnAdd();
            entity.Property(row => row.Amount).HasPrecision(18, 2);
            entity.Property(row => row.ComputedTotal)
                .HasPrecision(18, 2)
                .HasComputedColumnSql("\"Amount\" * 2", stored: true);
        });
}

public sealed class ComputedProfileModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => context is ComputedProfileContext profile
            ? (context.GetType(), profile.TableName, profile.Schema, profile.Mode, designTime)
            : (context.GetType(), designTime);
}
