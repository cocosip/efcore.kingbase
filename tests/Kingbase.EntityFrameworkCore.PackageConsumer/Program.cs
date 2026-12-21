using System;
using System.Linq;
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

var assembly = typeof(KingbaseCompatibilityMode).Assembly.GetName();
if (assembly.Name != "Kingbase.EntityFrameworkCore")
{
    throw new InvalidOperationException($"Unexpected assembly identity '{assembly.Name}'.");
}

if (assembly.Version?.ToString() != "10.0.0.0")
{
    throw new InvalidOperationException($"Unexpected assembly version '{assembly.Version}'.");
}

var modes = Enum.GetNames<KingbaseCompatibilityMode>();
if (modes.Length != 4
    || !modes.Contains(nameof(KingbaseCompatibilityMode.PostgreSql))
    || !modes.Contains(nameof(KingbaseCompatibilityMode.Oracle))
    || !modes.Contains(nameof(KingbaseCompatibilityMode.MySql))
    || !modes.Contains(nameof(KingbaseCompatibilityMode.SqlServer)))
{
    throw new InvalidOperationException("The provider enum must expose exactly the four explicit modes.");
}

const string connectionString =
    "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

foreach (var mode in Enum.GetValues<KingbaseCompatibilityMode>())
{
    var options = new DbContextOptionsBuilder<ConsumerContext>()
        .UseKingbase(connectionString, mode)
        .EnableKingbaseSchemaManagement("app")
        .Options;
    using var context = new ConsumerContext(options);

    if (!context.Database.IsKingbase())
    {
        throw new InvalidOperationException("Database.IsKingbase() returned false.");
    }

    var query = context.Items.Where(item => item.Name.Contains("x")).OrderBy(item => item.Id).Take(2).ToQueryString();
    var script = context.Database.GenerateCreateScript();
    var schemaQuoted = mode switch
    {
        KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle => script.Contains("\"app\"", StringComparison.Ordinal),
        KingbaseCompatibilityMode.MySql => script.Contains("`app`", StringComparison.Ordinal),
        KingbaseCompatibilityMode.SqlServer => script.Contains("[app]", StringComparison.Ordinal),
        _ => false
    };
    if (!query.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
        || !script.Contains("CREATE TABLE", StringComparison.OrdinalIgnoreCase)
        || !schemaQuoted)
    {
        throw new InvalidOperationException($"Package smoke check failed for mode {mode}.");
    }

    try
    {
        context.Database.EnsureDeleted();
        throw new InvalidOperationException("EnsureDeleted must throw NotSupportedException.");
    }
    catch (NotSupportedException)
    {
    }
}

Console.WriteLine("PackageConsumer passed for PostgreSql, Oracle, MySql and SqlServer.");

internal sealed class Item
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

internal sealed class ConsumerContext : DbContext
{
    public ConsumerContext(DbContextOptions<ConsumerContext> options)
        : base(options)
    {
    }

    public DbSet<Item> Items => Set<Item>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Item>().Property(item => item.Name).HasMaxLength(100);
}
