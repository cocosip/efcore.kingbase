namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public abstract class Shape
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class Circle : Shape
{
    public decimal Radius { get; set; }
}

public sealed class Square : Shape
{
    public decimal Side { get; set; }
}

public sealed class Address
{
    public string Street { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
}

public sealed class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Address Address { get; set; } = new();
    public List<Tag> Tags { get; set; } = [];
}

public sealed class Tag
{
    public int Id { get; set; }
    public string Label { get; set; } = string.Empty;
    public List<Customer> Customers { get; set; } = [];
}

public sealed class GraphContext : DbContext
{
    public GraphContext(DbContextOptions<GraphContext> options)
        : base(options)
    {
    }

    public DbSet<Shape> Shapes => Set<Shape>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Tag> Tags => Set<Tag>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Shape>(entity =>
        {
            entity.ToTable("Shapes");
            entity.HasDiscriminator<string>("kind")
                .HasValue<Circle>("circle")
                .HasValue<Square>("square");
            entity.Property<string>("kind").HasMaxLength(16);
            entity.Property(shape => shape.Name).HasMaxLength(100).IsRequired();
        });
        modelBuilder.Entity<Circle>().Property(circle => circle.Radius).HasPrecision(18, 2);
        modelBuilder.Entity<Square>().Property(square => square.Side).HasPrecision(18, 2);

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("Customers");
            entity.Property(customer => customer.Name).HasMaxLength(100).IsRequired();
            entity.OwnsOne(customer => customer.Address, address =>
            {
                address.Property(value => value.Street).HasMaxLength(200).IsRequired();
                address.Property(value => value.City).HasMaxLength(100).IsRequired();
            });
            entity.HasMany(customer => customer.Tags)
                .WithMany(tag => tag.Customers)
                .UsingEntity(join => join.ToTable("CustomerTags"));
        });
        modelBuilder.Entity<Tag>(entity =>
        {
            entity.ToTable("Tags");
            entity.Property(tag => tag.Label).HasMaxLength(50).IsRequired();
        });
    }
}

public sealed class GraphModelTests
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
    public void Owned_many_to_many_and_tph_generate_ddl_and_translate_queries(KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<GraphContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using var context = new GraphContext(options);

        var script = context.Database.GenerateCreateScript();
        var city = "Shanghai";
        var owned = context.Customers
            .Where(customer => customer.Address.City == city)
            .OrderBy(customer => customer.Id)
            .ToQueryString();
        var tags = context.Customers
            .Where(customer => customer.Tags.Any(tag => tag.Label.StartsWith("a")))
            .SelectMany(customer => customer.Tags)
            .Distinct()
            .ToQueryString();
        var circles = context.Shapes
            .OfType<Circle>()
            .Where(circle => circle.Radius > 1m)
            .ToQueryString();

        foreach (var table in new[] { "Shapes", "Customers", "Tags", "CustomerTags" })
        {
            Assert.Contains(table, script, StringComparison.Ordinal);
        }

        Assert.Contains("CREATE TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("kind", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@__city_0", owned, StringComparison.Ordinal);
        Assert.Contains("JOIN", tags, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DISTINCT", tags, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("kind", circles, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("circle", circles, StringComparison.Ordinal);
    }
}
