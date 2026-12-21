using System;
using Kingbase.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Kingbase.EntityFrameworkCore.ToolingConsumer;

public sealed class ToolingContext : DbContext
{
    public ToolingContext(DbContextOptions<ToolingContext> options)
        : base(options)
    {
    }

    public DbSet<ToolingItem> Items => Set<ToolingItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ToolingItem>(entity =>
        {
            entity.ToTable("ToolingItems");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(100).IsRequired();
            entity.Property(item => item.Active).HasDefaultValue(true);
            entity.Property(item => item.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        });
    }
}

public sealed class ToolingItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ToolingContextFactory : IDesignTimeDbContextFactory<ToolingContext>
{
    public ToolingContext CreateDbContext(string[] args)
    {
        var modeName = Environment.GetEnvironmentVariable("KINGBASE_TOOLING_MODE") ?? "PostgreSql";
        if (!Enum.TryParse<KingbaseCompatibilityMode>(modeName, ignoreCase: true, out var mode))
        {
            throw new InvalidOperationException($"Unknown KINGBASE_TOOLING_MODE '{modeName}'.");
        }

        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<ToolingContextFactory>(optional: true)
            .Build();
        var connectionString = Environment.GetEnvironmentVariable("KINGBASE_TOOLING_CONNECTION_STRING")
            ?? configuration[$"ConnectionStrings:Kingbase{mode}"];
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            if (Environment.GetEnvironmentVariable("KINGBASE_TOOLING_ALLOW_OFFLINE") == "1")
            {
                connectionString = "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false;Compatibility Mode=" + mode;
            }
            else
            {
                throw new InvalidOperationException(
                    $"Set ConnectionStrings:Kingbase{mode} in User Secrets (or KINGBASE_TOOLING_CONNECTION_STRING) before running tooling that connects to the database.");
            }
        }

        var schema = Environment.GetEnvironmentVariable("KINGBASE_TOOLING_SCHEMA")
            ?? configuration["Kingbase:Schema"]
            ?? "app";
        var options = new DbContextOptionsBuilder<ToolingContext>()
            .UseKingbase(connectionString, mode)
            .EnableKingbaseSchemaManagement(schema)
            .Options;
        return new ToolingContext(options);
    }
}
