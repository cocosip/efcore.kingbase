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
    public void Keyless_entity_is_rejected()
    {
        using var context = new KeylessContext(Options<KeylessContext>());
        Assert.ThrowsAny<Exception>(() => _ = context.Model);
    }

    [Fact]
    public void Tpt_inheritance_is_rejected()
    {
        using var context = new TptContext(Options<TptContext>());
        Assert.ThrowsAny<Exception>(() => _ = context.Model);
    }

    [Fact]
    public void Tpc_inheritance_is_rejected()
    {
        using var context = new TpcContext(Options<TpcContext>());
        Assert.ThrowsAny<Exception>(() => _ = context.Model);
    }

    [Fact]
    public void Entity_splitting_is_rejected()
    {
        using var context = new SplittingContext(Options<SplittingContext>());
        Assert.ThrowsAny<Exception>(() => _ = context.Model);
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
            => modelBuilder.Entity<KeylessEntity>().HasNoKey();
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
            => modelBuilder.Entity<BaseEntity>().UseTptMappingStrategy();
    }

    private sealed class TpcContext : DbContext
    {
        public TpcContext(DbContextOptions<TpcContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<BaseEntity>().UseTpcMappingStrategy();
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
