using Kingbase.EntityFrameworkCore.Storage;
using Kingbase.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class TypeMappingTests
{
    [Fact]
    public void PostgreSql_defaults_match_the_p0_baseline()
    {
        using var context = new TestContext(TestSupport.Options());
        var source = context.GetService<IRelationalTypeMappingSource>();

        Assert.Equal("boolean", source.FindMapping(typeof(bool))!.StoreType);
        Assert.Equal("smallint", source.FindMapping(typeof(short))!.StoreType);
        Assert.Equal("integer", source.FindMapping(typeof(int))!.StoreType);
        Assert.Equal("bigint", source.FindMapping(typeof(long))!.StoreType);
        Assert.Equal("numeric(20,0)", source.FindMapping(typeof(ulong))!.StoreType);
        Assert.Equal("numeric", source.FindMapping(typeof(decimal))!.StoreType);
        Assert.Equal("real", source.FindMapping(typeof(float))!.StoreType);
        Assert.Equal("double precision", source.FindMapping(typeof(double))!.StoreType);
        Assert.Equal("text", source.FindMapping(typeof(string))!.StoreType);
        Assert.Equal("bytea", source.FindMapping(typeof(byte[]))!.StoreType);
        Assert.Equal("uuid", source.FindMapping(typeof(Guid))!.StoreType);
        Assert.Equal("date", source.FindMapping(typeof(DateOnly))!.StoreType);
        Assert.Equal("time without time zone", source.FindMapping(typeof(TimeOnly))!.StoreType);
        Assert.Equal("timestamp without time zone", source.FindMapping(typeof(DateTime))!.StoreType);
        Assert.Equal("timestamp with time zone", source.FindMapping(typeof(DateTimeOffset))!.StoreType);
        Assert.Equal("interval", source.FindMapping(typeof(TimeSpan))!.StoreType);
    }

    [Fact]
    public void Oracle_mode_uses_native_profiles_and_does_not_fallback_to_postgresql()
    {
        using var context = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.Oracle));
        var source = context.GetService<IRelationalTypeMappingSource>();

        Assert.Equal("boolean", source.FindMapping(typeof(bool))!.StoreType);
        Assert.Equal("integer", source.FindMapping(typeof(int))!.StoreType);
        Assert.Equal("bigint", source.FindMapping(typeof(long))!.StoreType);
        Assert.Equal("number(20,0)", source.FindMapping(typeof(ulong))!.StoreType);
        Assert.Equal("number", source.FindMapping(typeof(decimal))!.StoreType);
        Assert.Equal("clob", source.FindMapping(typeof(string))!.StoreType);
        Assert.Equal("blob", source.FindMapping(typeof(byte[]))!.StoreType);
        Assert.Equal("char(36)", source.FindMapping(typeof(Guid))!.StoreType);
    }

    [Fact]
    public void MySql_single_precision_uses_float4_because_real_is_double()
    {
        using var context = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.MySql));
        var source = context.GetService<IRelationalTypeMappingSource>();

        Assert.Equal("float4", source.FindMapping(typeof(float))!.StoreType);
        Assert.Equal("double precision", source.FindMapping(typeof(double))!.StoreType);
    }

    [Fact]
    public void MySql_defaults_keep_fractional_temporal_precision_six()
    {
        using var context = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.MySql));
        var source = context.GetService<IRelationalTypeMappingSource>();

        Assert.Equal("time(6) without time zone", source.FindMapping(typeof(TimeOnly))!.StoreType);
        Assert.Equal("timestamp(6) without time zone", source.FindMapping(typeof(DateTime))!.StoreType);
        Assert.Equal("timestamp(6) without time zone", source.FindMapping(typeof(DateTimeOffset))!.StoreType);
    }

    [Fact]
    public void Model_uses_provider_store_types_and_identity()
    {
        using var postgres = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.PostgreSql));
        var entityType = postgres.Model.FindEntityType(typeof(TestEntity))!;

        Assert.Equal("character varying(100)", entityType.FindProperty(nameof(TestEntity.Name))!.GetColumnType());
        Assert.Equal("numeric(18,2)", entityType.FindProperty(nameof(TestEntity.Amount))!.GetColumnType());
        Assert.Equal("uuid", entityType.FindProperty(nameof(TestEntity.Key))!.GetColumnType());
        Assert.Equal("integer", entityType.FindProperty(nameof(TestEntity.Id))!.GetColumnType());
        Assert.Equal(
            KingbaseValueGenerationStrategy.IdentityByDefault,
            entityType.FindProperty(nameof(TestEntity.Id))!.GetValueGenerationStrategy());
    }

    [Fact]
    public void Decimal_precision_outside_profile_fails_model_building()
    {
        var options = new DbContextOptionsBuilder<BadContext>()
            .UseKingbase(TestSupport.ConnectionString, KingbaseCompatibilityMode.PostgreSql)
            .Options;
        using var context = new BadContext(options);

        Assert.ThrowsAny<Exception>(() => _ = context.Model);
    }

    private sealed class BadContext : DbContext
    {
        public BadContext(DbContextOptions<BadContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<TestEntity>().Property(value => value.Amount).HasPrecision(39, 2);
    }
}
