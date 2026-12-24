using KingbaseConnector;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class TypeFacetTests
{
    public static IEnumerable<object[]> Modes()
    {
        yield return new object[] { KingbaseCompatibilityMode.PostgreSql };
        yield return new object[] { KingbaseCompatibilityMode.Oracle };
        yield return new object[] { KingbaseCompatibilityMode.MySql };
        yield return new object[] { KingbaseCompatibilityMode.SqlServer };
    }

    private sealed class FacetContext : DbContext
    {
        private readonly Action<ModelBuilder> _configure;

        public FacetContext(DbContextOptions<FacetContext> options, Action<ModelBuilder> configure)
            : base(options)
            => _configure = configure;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => _configure(modelBuilder);
    }

    private static void AssertModelRejected(
        KingbaseCompatibilityMode mode,
        Action<ModelBuilder> configure)
    {
        var options = new DbContextOptionsBuilder<FacetContext>()
            .UseKingbase(TestSupport.ConnectionString, mode)
            .Options;
        using var context = new FacetContext(options, configure);
        Assert.ThrowsAny<Exception>(() => _ = context.Model);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Fixed_length_text_without_length_is_rejected(KingbaseCompatibilityMode mode)
        => AssertModelRejected(mode, builder =>
            builder.Entity<TestEntity>().Property(value => value.Name).IsFixedLength());

    [Theory]
    [MemberData(nameof(Modes))]
    public void Binary_length_facet_is_rejected(KingbaseCompatibilityMode mode)
        => AssertModelRejected(mode, builder =>
            builder.Entity<TestEntity>().Property(value => value.Payload).HasMaxLength(16));

    [Theory]
    [MemberData(nameof(Modes))]
    public void Guid_length_facet_is_rejected(KingbaseCompatibilityMode mode)
        => AssertModelRejected(mode, builder =>
            builder.Entity<TestEntity>().Property(value => value.Key).HasMaxLength(36));

    [Theory]
    [MemberData(nameof(Modes))]
    public void Temporal_precision_above_six_is_rejected(KingbaseCompatibilityMode mode)
        => AssertModelRejected(mode, builder =>
            builder.Entity<TestEntity>().Property(value => value.CreatedAt).HasPrecision(7));

    [Theory]
    [MemberData(nameof(Modes))]
    public void Decimal_scale_above_precision_is_rejected(KingbaseCompatibilityMode mode)
        => AssertModelRejected(mode, builder =>
            builder.Entity<TestEntity>().Property(value => value.Amount).HasPrecision(5, 6));

    [Theory]
    [MemberData(nameof(Modes))]
    public void DateTime_parameters_with_utc_or_local_kind_are_rejected(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var mapping = context.GetService<IRelationalTypeMappingSource>().FindMapping(typeof(DateTime))!;
        using var command = new KingbaseCommand();

        foreach (var kind in new[] { DateTimeKind.Utc, DateTimeKind.Local })
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                mapping.CreateParameter(command, "@value", new DateTime(2024, 2, 29, 12, 0, 0, kind)));
            Assert.Contains("Unspecified", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Text_literals_with_nul_are_rejected(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var mapping = context.GetService<IRelationalTypeMappingSource>().FindMapping(typeof(string))!;

        Assert.Throws<ArgumentException>(() => mapping.GenerateSqlLiteral("a\0b"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Bounded_string_parameters_and_literals_reject_oversized_values(KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<BoundedStringContext>()
            .UseKingbase(TestSupport.ConnectionString, mode)
            .Options;
        using var context = new BoundedStringContext(options);
        var entity = context.Model.FindEntityType(typeof(BoundedStringEntity))!;
        var variableMapping = entity.FindProperty(nameof(BoundedStringEntity.Value))!.GetRelationalTypeMapping();
        var fixedMapping = entity.FindProperty(nameof(BoundedStringEntity.FixedCode))!.GetRelationalTypeMapping();
        using var command = new KingbaseCommand();

        foreach (var mapping in new[] { variableMapping, fixedMapping })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => mapping.CreateParameter(command, "@p", "12345"));
            Assert.Throws<ArgumentOutOfRangeException>(() => mapping.GenerateSqlLiteral("12345"));
            var accepted = (KingbaseParameter)mapping.CreateParameter(command, "@ok", "1234");
            Assert.Equal("1234", accepted.Value);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Integer_mappings_reject_values_outside_the_target_store_range(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var source = context.GetService<IRelationalTypeMappingSource>();
        using var command = new KingbaseCommand();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => source.FindMapping(typeof(short))!.CreateParameter(command, "@s", short.MaxValue + 1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => source.FindMapping(typeof(int))!.CreateParameter(command, "@i", (long)int.MaxValue + 1));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Explicit_unsupported_store_types_are_rejected(KingbaseCompatibilityMode mode)
        => AssertModelRejected(mode, builder =>
            builder.Entity<TestEntity>().Property(value => value.Name).HasColumnType("geography"));

    [Fact]
    public void Oracle_clob_rejects_length_and_fixed_length_facets()
    {
        AssertModelRejected(KingbaseCompatibilityMode.Oracle, builder =>
            builder.Entity<TestEntity>().Property(value => value.Name).HasColumnType("clob").HasMaxLength(10));
        AssertModelRejected(KingbaseCompatibilityMode.Oracle, builder =>
            builder.Entity<TestEntity>().Property(value => value.Name).HasColumnType("clob").IsFixedLength());
        AssertModelRejected(KingbaseCompatibilityMode.Oracle, builder =>
            builder.Entity<TestEntity>().Property(value => value.Name).HasColumnType("character varying(16)").IsFixedLength());
    }

    [Fact]
    public void Oracle_clob_without_facets_maps_to_clob()
    {
        var options = new DbContextOptionsBuilder<OracleClobContext>()
            .UseKingbase(TestSupport.ConnectionString, KingbaseCompatibilityMode.Oracle)
            .Options;
        using var context = new OracleClobContext(options);

        var columnType = context.Model.FindEntityType(typeof(TestEntity))!
            .FindProperty(nameof(TestEntity.Name))!
            .GetColumnType();
        Assert.Equal("clob", columnType);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Explicit_supported_store_types_map_with_mode_specific_declarations(KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<ExplicitStoreContext>()
            .UseKingbase(TestSupport.ConnectionString, mode)
            .Options;
        using var context = new ExplicitStoreContext(options);
        var entity = context.Model.FindEntityType(typeof(ExplicitStoreEntity))!;
        var textType = entity.FindProperty(nameof(ExplicitStoreEntity.Name))!.GetColumnType();
        var amountType = entity.FindProperty(nameof(ExplicitStoreEntity.Amount))!.GetColumnType();

        if (mode == KingbaseCompatibilityMode.Oracle)
        {
            Assert.Equal("varchar2(16)", textType);
            Assert.Equal("number(10,2)", amountType);
        }
        else
        {
            Assert.Equal("character varying(16)", textType);
            Assert.Equal("numeric(10,2)", amountType);
        }
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql, "decode('00ABFF','hex')")]
    [InlineData(KingbaseCompatibilityMode.Oracle, "hextoraw('00ABFF')")]
    [InlineData(KingbaseCompatibilityMode.MySql, "X'00ABFF'")]
    [InlineData(KingbaseCompatibilityMode.SqlServer, "0x00ABFF")]
    public void Binary_literals_use_the_mode_specific_hex_syntax(
        KingbaseCompatibilityMode mode,
        string expected)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var mapping = context.GetService<IRelationalTypeMappingSource>().FindMapping(typeof(byte[]))!;

        Assert.Equal(expected, mapping.GenerateSqlLiteral(new byte[] { 0x00, 0xAB, 0xFF }));
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql, true)]
    [InlineData(KingbaseCompatibilityMode.Oracle, false)]
    [InlineData(KingbaseCompatibilityMode.MySql, false)]
    [InlineData(KingbaseCompatibilityMode.SqlServer, false)]
    public void Non_finite_floating_literals_are_pg_only_until_profile_proof(
        KingbaseCompatibilityMode mode,
        bool supported)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var source = context.GetService<IRelationalTypeMappingSource>();
        var floatMapping = source.FindMapping(typeof(float))!;
        var doubleMapping = source.FindMapping(typeof(double))!;

        if (supported)
        {
            Assert.Equal("CAST('NaN' AS real)", floatMapping.GenerateSqlLiteral(float.NaN));
            Assert.Equal("CAST('Infinity' AS double precision)", doubleMapping.GenerateSqlLiteral(double.PositiveInfinity));
            Assert.Equal("CAST('-Infinity' AS double precision)", doubleMapping.GenerateSqlLiteral(double.NegativeInfinity));
        }
        else
        {
            Assert.Throws<NotSupportedException>(() => floatMapping.GenerateSqlLiteral(float.NaN));
            Assert.Throws<NotSupportedException>(() => doubleMapping.GenerateSqlLiteral(double.PositiveInfinity));
            Assert.Throws<NotSupportedException>(() => doubleMapping.GenerateSqlLiteral(double.NegativeInfinity));
            using var command = new KingbaseCommand();
            Assert.Throws<NotSupportedException>(() => floatMapping.CreateParameter(command, "@f", float.NaN));
            Assert.Throws<NotSupportedException>(() => doubleMapping.CreateParameter(command, "@d", double.PositiveInfinity));
            Assert.Throws<NotSupportedException>(() => doubleMapping.CreateParameter(command, "@d", double.NegativeInfinity));
        }
    }

    private sealed class BoundedStringEntity
    {
        public int Id { get; set; }
        public string Value { get; set; } = string.Empty;
        public string FixedCode { get; set; } = string.Empty;
    }

    private sealed class BoundedStringContext : DbContext
    {
        public BoundedStringContext(DbContextOptions<BoundedStringContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<BoundedStringEntity>(entity =>
            {
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Value).HasMaxLength(4);
                entity.Property(item => item.FixedCode).HasMaxLength(4).IsFixedLength();
            });
    }

    private sealed class ExplicitStoreEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }

    private sealed class ExplicitStoreContext : DbContext
    {
        public ExplicitStoreContext(DbContextOptions<ExplicitStoreContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<ExplicitStoreEntity>(entity =>
            {
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasColumnType("character varying(16)");
                entity.Property(item => item.Amount).HasColumnType("numeric(10,2)");
            });
    }

    private sealed class OracleClobContext : DbContext
    {
        public OracleClobContext(DbContextOptions<OracleClobContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<TestEntity>().Property(value => value.Name).HasColumnType("clob");
    }
}
