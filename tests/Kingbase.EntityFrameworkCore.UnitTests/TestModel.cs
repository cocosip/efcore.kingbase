using System.Data.Common;
using Kingbase.EntityFrameworkCore.Internal;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class TestEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid Key { get; set; }
    public byte[] Payload { get; set; } = [];
    public DateOnly Day { get; set; }
    public TimeOnly Time { get; set; }
    public TimeSpan Duration { get; set; }
}

public sealed class TestContext : DbContext
{
    public TestContext(DbContextOptions<TestContext> options)
        : base(options)
    {
    }

    public DbSet<TestEntity> Entities => Set<TestEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TestEntity>(entity =>
        {
            entity.Property(value => value.Name).HasMaxLength(100);
            entity.Property(value => value.Amount).HasPrecision(18, 2);
        });
    }
}

internal static class TestSupport
{
    internal const string ConnectionString =
        "Host=localhost;Port=54321;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

    internal static DbContextOptions<TestContext> Options(
        KingbaseCompatibilityMode mode = KingbaseCompatibilityMode.PostgreSql,
        string? schema = null)
    {
        var builder = new DbContextOptionsBuilder<TestContext>()
            .UseKingbase(ConnectionString, mode);
        if (schema is not null)
        {
            builder.EnableKingbaseSchemaManagement(schema);
        }

        return builder.Options;
    }

    internal static KingbaseOptionsExtension Extension(IDbContextOptions options)
        => options.FindExtension<KingbaseOptionsExtension>()
            ?? throw new InvalidOperationException("Kingbase extension was not found.");

    internal static DbConnection Connection(string connectionString)
        => new KingbaseConnection(connectionString);
}
