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
    public void Explicit_unsupported_store_types_are_rejected(KingbaseCompatibilityMode mode)
        => AssertModelRejected(mode, builder =>
            builder.Entity<TestEntity>().Property(value => value.Name).HasColumnType("json"));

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
}
