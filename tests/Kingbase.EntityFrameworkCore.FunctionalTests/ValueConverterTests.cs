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

    [Theory]
    [MemberData(nameof(Modes))]
    public void Custom_value_converters_compose_with_ddl_and_parameterized_queries(KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<CustomConvertedContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using var context = new CustomConvertedContext(options);
        var code = new CustomCode("alpha");
        var score = new CustomScore(7);

        var script = context.Database.GenerateCreateScript();
        var sql = context.Rows
            .Where(row => row.Code == code && row.Score == score)
            .ToQueryString();
        var codeMapping = context.Model.FindEntityType(typeof(CustomConvertedRow))!
            .FindProperty(nameof(CustomConvertedRow.Code))!
            .GetRelationalTypeMapping();

        Assert.Contains("CREATE TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Code", script, StringComparison.Ordinal);
        Assert.Contains("Score", script, StringComparison.Ordinal);
        Assert.Contains("WHERE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("k:ALPHA", codeMapping.Converter!.ConvertToProvider(code));
        Assert.Equal(new CustomCode("ALPHA"), codeMapping.Converter.ConvertFromProvider("k:ALPHA"));
        Assert.Equal("alpha", code.Value);
    }
}

public readonly record struct CustomCode(string Value);

public readonly record struct CustomScore(int Points);

public sealed class CustomConvertedRow
{
    public int Id { get; set; }
    public CustomCode Code { get; set; }
    public CustomScore Score { get; set; }
}

public sealed class CustomConvertedContext : DbContext
{
    public CustomConvertedContext(DbContextOptions<CustomConvertedContext> options)
        : base(options)
    {
    }

    public DbSet<CustomConvertedRow> Rows => Set<CustomConvertedRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<CustomConvertedRow>(entity =>
        {
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Code).HasConversion(
                    new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<CustomCode, string>(
                        value => "k:" + value.Value.ToUpperInvariant(),
                        value => new CustomCode(value.Substring(2))))
                .HasMaxLength(20)
                .IsRequired();
            entity.Property(row => row.Score).HasConversion(
                    new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<CustomScore, int>(
                        value => value.Points + 100,
                        value => new CustomScore(value - 100)))
                .IsRequired();
        });
}
