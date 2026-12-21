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
}
