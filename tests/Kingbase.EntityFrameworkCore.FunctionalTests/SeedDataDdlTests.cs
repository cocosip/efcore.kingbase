namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class SeedEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class SeedContext : DbContext
{
    public SeedContext(DbContextOptions<SeedContext> options)
        : base(options)
    {
    }

    public DbSet<SeedEntity> Entities => Set<SeedEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<SeedEntity>();
        entity.ToTable("SeedEntities");
        entity.Property(value => value.Name).HasMaxLength(50).IsRequired();
        entity.HasData(new SeedEntity { Id = 1, Name = "seed-row" });
    }
}

public sealed class SeedDataDdlTests
{
    private const string ConnectionString =
        "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql)]
    [InlineData(KingbaseCompatibilityMode.Oracle)]
    [InlineData(KingbaseCompatibilityMode.MySql)]
    [InlineData(KingbaseCompatibilityMode.SqlServer)]
    public void Create_script_includes_seed_rows_without_connecting(KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<SeedContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using var context = new SeedContext(options);

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("SeedEntities", script, StringComparison.Ordinal);
        Assert.Contains("INSERT INTO", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("seed-row", script, StringComparison.Ordinal);
        Assert.DoesNotContain("host=does-not-exist.invalid", script, StringComparison.OrdinalIgnoreCase);
    }
}
