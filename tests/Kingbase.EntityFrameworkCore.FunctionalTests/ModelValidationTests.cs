namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class ModelValidationTests
{
    private static DbContextOptions<T> Options<T>()
        where T : DbContext
        => new DbContextOptionsBuilder<T>()
            .UseKingbase(
                "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false",
                KingbaseCompatibilityMode.PostgreSql)
            .EnableKingbaseSchemaManagement("app")
            .Options;

    [Fact]
    public void Keyless_entity_builds_query_only_model()
    {
        using var context = new KeylessContext(Options<KeylessContext>());
        var entity = Assert.Single(context.Model.GetEntityTypes());
        Assert.Null(entity.FindPrimaryKey());
        Assert.DoesNotContain("CREATE TABLE", context.Database.GenerateCreateScript(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Tpt_inheritance_builds_models_and_ddl()
    {
        using var context = new TptContext(Options<TptContext>());
        var script = context.Database.GenerateCreateScript();
        Assert.Contains("\"app\".\"BaseEntity\"", script, StringComparison.Ordinal);
        Assert.Contains("\"app\".\"DerivedEntity\"", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Tpc_inheritance_builds_models_and_ddl()
    {
        using var context = new TpcContext(Options<TpcContext>());
        var script = context.Database.GenerateCreateScript();
        Assert.Contains("\"app\".\"BaseEntity\"", script, StringComparison.Ordinal);
        Assert.Contains("\"app\".\"DerivedEntity\"", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Entity_splitting_builds_models_and_ddl()
    {
        using var context = new SplittingContext(Options<SplittingContext>());
        var script = context.Database.GenerateCreateScript();
        Assert.Contains("\"app\".\"SplitEntity\"", script, StringComparison.Ordinal);
        Assert.Contains("\"app\".\"SplitDetails\"", script, StringComparison.Ordinal);
    }

    [Fact]
    public void RowVersion_property_is_rejected()
    {
        using var context = new RowVersionContext(Options<RowVersionContext>());
        Assert.ThrowsAny<Exception>(() => _ = context.Model);
    }

    [Fact]
    public void Primitive_collection_property_is_rejected()
    {
        using var context = new CollectionPropertyContext(Options<CollectionPropertyContext>());
        Assert.ThrowsAny<Exception>(() => _ = context.Model);
    }

    private sealed class KeylessContext : DbContext
    {
        public KeylessContext(DbContextOptions<KeylessContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<KeylessEntity>().HasNoKey().ToView("KeylessView");
    }

    private sealed class KeylessEntity
    {
        public int Id { get; set; }
    }

    private class BaseEntity
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class DerivedEntity : BaseEntity
    {
        public string? Extra { get; set; }
    }

    private sealed class TptContext : DbContext
    {
        public TptContext(DbContextOptions<TptContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<BaseEntity>().UseTptMappingStrategy();
            modelBuilder.Entity<DerivedEntity>();
        }
    }

    private sealed class TpcContext : DbContext
    {
        public TpcContext(DbContextOptions<TpcContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<BaseEntity>().UseTpcMappingStrategy();
            modelBuilder.Entity<DerivedEntity>();
        }
    }

    private sealed class SplitEntity
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? Detail { get; set; }
    }

    private sealed class SplittingContext : DbContext
    {
        public SplittingContext(DbContextOptions<SplittingContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<SplitEntity>().SplitToTable("SplitDetails", table => table.Property(value => value.Detail));
    }

    private sealed class VersionedEntity
    {
        public int Id { get; set; }
        public byte[]? Version { get; set; }
    }

    private sealed class RowVersionContext : DbContext
    {
        public RowVersionContext(DbContextOptions<RowVersionContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<VersionedEntity>().Property(value => value.Version).IsRowVersion();
    }

    private sealed class CollectionEntity
    {
        public int Id { get; set; }
        public int[] Values { get; set; } = [];
    }

    private sealed class CollectionPropertyContext : DbContext
    {
        public CollectionPropertyContext(DbContextOptions<CollectionPropertyContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<CollectionEntity>();
    }
}
