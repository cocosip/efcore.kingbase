using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

var mode = Enum.Parse<KingbaseCompatibilityMode>(Environment.GetEnvironmentVariable("AOT_MODE") ?? "PostgreSql");
var live = Environment.GetEnvironmentVariable("AOT_LIVE") == "1";
var regular = Environment.GetEnvironmentVariable("AOT_REGULAR") == "1";
var schema = Environment.GetEnvironmentVariable("AOT_SCHEMA") ?? "efcore_live";
var connectionString = live
    ? Environment.GetEnvironmentVariable("KB_AOT_CONNECTION")!
    : "Host=offline.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false";
var options = new DbContextOptionsBuilder<ProbeContext>()
    .UseKingbase(connectionString, mode)
    .EnableKingbaseSchemaManagement(schema)
    .Options;
await using var context = new ProbeContext(options);
_ = context.Model;
var persistedAnnotation = context.Model.FindEntityType(typeof(ProbeItem))!
    .FindProperty(nameof(ProbeItem.Name))!
    .FindAnnotation("KingbaseNativeAot:Probe")?.Value;
if (!Equals(persistedAnnotation, "persisted"))
{
    throw new InvalidOperationException("Compiled model annotation 'KingbaseNativeAot:Probe' was not preserved.");
}
if (!live)
{
    Console.WriteLine("ok " + mode);
    return;
}

var tableName = "\"" + schema.Replace("\"", "\"\"", StringComparison.Ordinal) + "\".\"kbaot9_items\"";
try
{
    await context.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS " + tableName);
    await context.Database.ExecuteSqlRawAsync(
        "CREATE TABLE " + tableName
        + " (\"Id\" integer NOT NULL PRIMARY KEY, \"Name\" character varying(50) NOT NULL)");
    await context.Database.ExecuteSqlRawAsync(
        "INSERT INTO " + tableName + " (\"Id\", \"Name\") VALUES (1, 'fixed'), (2, 'other')");
    var repository = new ProbeRepository(context);
    IReadOnlyList<ProbeItem> rows = regular
        ? context.Items.Where(item => item.Name == "fixed").ToList()
        : repository.All();
    Console.WriteLine("rows=" + string.Join(",", rows.Select(row => row.Id + ":" + row.Name)));

    context.Items.Add(new ProbeItem { Id = 10, Name = "compiled-write" });
    await context.SaveChangesAsync();
    var connection = context.Database.GetDbConnection();
    await context.Database.OpenConnectionAsync();
    async Task<string?> ScalarAsync()
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"Name\" FROM " + tableName + " WHERE \"Id\" = 10";
        return await command.ExecuteScalarAsync() as string;
    }

    if (await ScalarAsync() != "compiled-write")
    {
        throw new InvalidOperationException("Compiled model insert did not round-trip.");
    }

    var written = await context.Items.FindAsync(10)
        ?? throw new InvalidOperationException("Compiled model could not find the inserted row.");
    written.Name = "compiled-update";
    await context.SaveChangesAsync();
    if (await ScalarAsync() != "compiled-update")
    {
        throw new InvalidOperationException("Compiled model update did not round-trip.");
    }

    context.Items.Remove(written);
    await context.SaveChangesAsync();
    if (await ScalarAsync() is not null)
    {
        throw new InvalidOperationException("Compiled model delete did not round-trip.");
    }

    Console.WriteLine("annotations-and-writes=ok");
}
finally
{
    await context.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS " + tableName);
}

public class ProbeItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class ProbeRepository
{
    private readonly ProbeContext _context;

    public ProbeRepository(ProbeContext context) => _context = context;

    // Precompiled-query interception requires a literal, constant query at a fixed source location.
    public List<ProbeItem> All()
        => _context.Items.Where(item => item.Name == "fixed").ToList();
}

public sealed class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
{
    public DbSet<ProbeItem> Items => Set<ProbeItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var item = modelBuilder.Entity<ProbeItem>().ToTable("kbaot9_items", "efcore_live");
        item.HasKey(value => value.Id);
        item.Property(value => value.Id).ValueGeneratedNever();
        item.Property(value => value.Name).HasMaxLength(50).IsRequired()
            .HasAnnotation("KingbaseNativeAot:Probe", "persisted");
    }
}

public sealed class Factory : IDesignTimeDbContextFactory<ProbeContext>
{
    public ProbeContext CreateDbContext(string[] args)
    {
        var mode = Enum.Parse<KingbaseCompatibilityMode>(Environment.GetEnvironmentVariable("AOT_MODE") ?? "PostgreSql");
        return new ProbeContext(new DbContextOptionsBuilder<ProbeContext>()
            .UseKingbase(
                "Host=offline.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false",
                mode)
            .EnableKingbaseSchemaManagement("efcore_live")
            .Options);
    }
}
