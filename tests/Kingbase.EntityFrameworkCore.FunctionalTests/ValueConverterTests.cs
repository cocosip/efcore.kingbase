namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public enum CacheState
{
    Unknown,
    Ready
}

public sealed class ConvertedEntity
{
    public int Id { get; set; }
    public CacheState State { get; set; }
    public CacheState? NullableState { get; set; }
}

public sealed class ConvertedContext : DbContext
{
    public ConvertedContext(DbContextOptions<ConvertedContext> options)
        : base(options)
    {
    }

    public DbSet<ConvertedEntity> Entities => Set<ConvertedEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<ConvertedEntity>();
        entity.Property(value => value.State).HasConversion<string>().HasMaxLength(20);
    }
}

public sealed class ValueConverterTests
{
    private const string ConnectionString =
        "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

    public static IEnumerable<object[]> Modes()
    {
        yield return new object[] { KingbaseCompatibilityMode.PostgreSql };
        yield return new object[] { KingbaseCompatibilityMode.Oracle };
        yield return new object[] { KingbaseCompatibilityMode.MySql };
        yield return new object[] { KingbaseCompatibilityMode.SqlServer };
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void String_and_default_integer_enum_converters_map_and_parameterize(KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<ConvertedContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using var context = new ConvertedContext(options);
        var state = CacheState.Ready;

        var script = context.Database.GenerateCreateScript();
        var sql = context.Entities
            .Where(entity => entity.State == state && entity.NullableState == CacheState.Unknown)
            .ToQueryString();

        Assert.Contains("CREATE TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("State", script, StringComparison.Ordinal);
        Assert.Contains("NullableState", script, StringComparison.Ordinal);
        Assert.Contains("WHERE", sql, StringComparison.OrdinalIgnoreCase);
    }
}
