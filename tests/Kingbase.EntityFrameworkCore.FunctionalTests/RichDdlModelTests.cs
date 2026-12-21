namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class ParentRecord
{
    public int TenantId { get; set; }
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int ComputedValue { get; set; }
}

public sealed class CascadeChild
{
    public int Id { get; set; }
    public int ParentTenantId { get; set; }
    public int ParentId { get; set; }
}

public sealed class RestrictChild
{
    public int Id { get; set; }
    public int ParentTenantId { get; set; }
    public int ParentId { get; set; }
}

public sealed class SetNullChild
{
    public int Id { get; set; }
    public int? ParentTenantId { get; set; }
    public int? ParentId { get; set; }
}

public sealed class NoActionChild
{
    public int Id { get; set; }
    public int ParentTenantId { get; set; }
    public int ParentId { get; set; }
}

public class RichDdlContext : DbContext
{
    public RichDdlContext(DbContextOptions<RichDdlContext> options)
        : base(options)
    {
    }

    protected virtual bool IncludeComputed => true;

    public DbSet<ParentRecord> Parents => Set<ParentRecord>();
    public DbSet<CascadeChild> CascadeChildren => Set<CascadeChild>();
    public DbSet<RestrictChild> RestrictChildren => Set<RestrictChild>();
    public DbSet<SetNullChild> SetNullChildren => Set<SetNullChild>();
    public DbSet<NoActionChild> NoActionChildren => Set<NoActionChild>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ParentRecord>(entity =>
        {
            entity.ToTable("Parents", table =>
            {
                table.HasComment("Parent records");
                table.HasCheckConstraint("CK_Parents_Code", "1 = 1");
            });
            entity.HasKey(parent => new { parent.TenantId, parent.Id });
            entity.Property(parent => parent.TenantId).ValueGeneratedNever();
            entity.Property(parent => parent.Code).HasMaxLength(20).IsRequired().HasComment("Business code");
            entity.Property(parent => parent.Name).HasMaxLength(100).HasDefaultValue("unknown").IsRequired();
            entity.Property(parent => parent.Status).HasMaxLength(10).HasDefaultValueSql("'active'").IsRequired();
            if (IncludeComputed)
            {
                entity.Property(parent => parent.ComputedValue).HasComputedColumnSql("1 + 1", stored: true);
            }
            entity.HasAlternateKey(parent => new { parent.TenantId, parent.Code });
            entity.HasIndex(parent => new { parent.TenantId, parent.Code })
                .IsUnique()
                .HasDatabaseName("IX_Parents_Tenant_Code");
        });

        ConfigureChild<CascadeChild>(modelBuilder, "CascadeChildren", DeleteBehavior.Cascade, nullable: false);
        ConfigureChild<RestrictChild>(modelBuilder, "RestrictChildren", DeleteBehavior.Restrict, nullable: false);
        ConfigureChild<SetNullChild>(modelBuilder, "SetNullChildren", DeleteBehavior.SetNull, nullable: true);
        ConfigureChild<NoActionChild>(modelBuilder, "NoActionChildren", DeleteBehavior.NoAction, nullable: false);
    }

    private static void ConfigureChild<TChild>(
        ModelBuilder modelBuilder,
        string tableName,
        DeleteBehavior deleteBehavior,
        bool nullable)
        where TChild : class
    {
        modelBuilder.Entity<TChild>(entity =>
        {
            entity.ToTable(tableName);
            if (nullable)
            {
                entity.Property("ParentTenantId").IsRequired(false);
                entity.Property("ParentId").IsRequired(false);
            }

            entity.HasOne<ParentRecord>()
                .WithMany()
                .HasForeignKey("ParentTenantId", "ParentId")
                .HasPrincipalKey(parent => new { parent.TenantId, parent.Id })
                .OnDelete(deleteBehavior);
        });
    }
}

public sealed class SqlServerRichDdlContext : RichDdlContext
{
    public SqlServerRichDdlContext(DbContextOptions<RichDdlContext> options)
        : base(options)
    {
    }

    protected override bool IncludeComputed => false;
}

public sealed class RichDdlModelTests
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
    public void Create_script_covers_composite_keys_foreign_key_actions_constraints_indexes_and_comments(
        KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<RichDdlContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using RichDdlContext context = mode == KingbaseCompatibilityMode.SqlServer
            ? new SqlServerRichDdlContext(options)
            : new RichDdlContext(options);

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("CREATE TABLE", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Parents", script, StringComparison.Ordinal);
        Assert.Contains("CascadeChildren", script, StringComparison.Ordinal);
        Assert.Contains("RestrictChildren", script, StringComparison.Ordinal);
        Assert.Contains("SetNullChildren", script, StringComparison.Ordinal);
        Assert.Contains("NoActionChildren", script, StringComparison.Ordinal);
        Assert.Contains("PRIMARY KEY", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("TenantId", script, StringComparison.Ordinal);
        Assert.Contains("FOREIGN KEY", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ON DELETE CASCADE", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ON DELETE RESTRICT", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ON DELETE SET NULL", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("UNIQUE", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CHECK", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CK_Parents_Code", script, StringComparison.Ordinal);
        Assert.Contains("IX_Parents_Tenant_Code", script, StringComparison.Ordinal);
        Assert.Contains("CREATE UNIQUE INDEX", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Parent records", script, StringComparison.Ordinal);
        Assert.Contains("Business code", script, StringComparison.Ordinal);
        Assert.Contains("unknown", script, StringComparison.Ordinal);
        Assert.Contains("active", script, StringComparison.Ordinal);
        if (mode != KingbaseCompatibilityMode.SqlServer)
        {
            Assert.Contains("1 + 1", script, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SqlServer_computed_columns_fail_before_ddl_generation()
    {
        var options = new DbContextOptionsBuilder<RichDdlContext>()
            .UseKingbase(ConnectionString, KingbaseCompatibilityMode.SqlServer)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using var context = new RichDdlContext(options);

        var exception = Assert.Throws<NotSupportedException>(() => context.Database.GenerateCreateScript());

        Assert.Contains("Computed columns are not supported", exception.Message, StringComparison.Ordinal);
    }
}
