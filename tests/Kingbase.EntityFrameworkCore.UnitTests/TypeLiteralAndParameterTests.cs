using System.Data;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class TypeLiteralAndParameterTests
{
    public static IEnumerable<object[]> Modes()
    {
        yield return [KingbaseCompatibilityMode.PostgreSql];
        yield return [KingbaseCompatibilityMode.Oracle];
        yield return [KingbaseCompatibilityMode.MySql];
        yield return [KingbaseCompatibilityMode.SqlServer];
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Every_profile_type_produces_a_literal_and_typed_parameter(
        KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var source = context.GetService<IRelationalTypeMappingSource>();
        var values = new (Type Type, object Value)[]
        {
            (typeof(bool), true),
            (typeof(short), (short)-12),
            (typeof(int), -34),
            (typeof(long), 56L),
            (typeof(ulong), ulong.MaxValue),
            (typeof(decimal), 123.45m),
            (typeof(float), 1.5f),
            (typeof(double), -2.25d),
            (typeof(string), "O'Brien\\line\nnext"),
            (typeof(byte[]), new byte[] { 0, 1, 255 }),
            (typeof(Guid), Guid.Parse("11111111-2222-3333-4444-555555555555")),
            (typeof(DateOnly), new DateOnly(2024, 2, 29)),
            (typeof(TimeOnly), new TimeOnly(23, 59, 59)),
            (typeof(DateTime), new DateTime(2024, 2, 29, 23, 59, 59, DateTimeKind.Unspecified)),
            (typeof(DateTimeOffset), new DateTimeOffset(2024, 2, 29, 23, 59, 59, TimeSpan.FromHours(8))),
            (typeof(TimeSpan), TimeSpan.FromTicks(-1234560))
        };

        foreach (var (type, value) in values)
        {
            var mapping = source.FindMapping(type);
            Assert.NotNull(mapping);
            var literal = mapping!.GenerateSqlLiteral(value);
            Assert.False(string.IsNullOrWhiteSpace(literal), $"{mode}:{type}");

            using var command = new KingbaseCommand();
            var parameter = mapping.CreateParameter(command, "@value", value, nullable: true);
            Assert.IsType<KingbaseParameter>(parameter);
            Assert.Equal(ParameterDirection.Input, parameter.Direction);
            Assert.True(parameter.IsNullable);
            Assert.NotEqual(DBNull.Value, parameter.Value);

            var nullParameter = mapping.CreateParameter(command, "@null", null, nullable: true);
            Assert.Equal(DBNull.Value, nullParameter.Value);
            Assert.IsType<KingbaseParameter>(nullParameter);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void String_literals_escape_quotes_backslashes_and_newlines(
        KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var mapping = context.GetService<IRelationalTypeMappingSource>().FindMapping(typeof(string))!;

        var literal = mapping.GenerateSqlLiteral("a'b\\c\nd");

        Assert.Contains("''", literal, StringComparison.Ordinal);
        Assert.Contains("\n", literal, StringComparison.Ordinal);
        if (mode is KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.MySql)
        {
            Assert.Contains(@"\\", literal, StringComparison.Ordinal);
            Assert.StartsWith("E'", literal, StringComparison.Ordinal);
        }
        else
        {
            Assert.StartsWith("'", literal, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Numeric_mapping_accepts_integral_clr_values_for_literals(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var mapping = context.GetService<IRelationalTypeMappingSource>().FindMapping(typeof(decimal))!;

        var literal = mapping.GenerateSqlLiteral(0);

        Assert.Equal("0", literal);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Provider_parameter_types_are_mode_specific(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var source = context.GetService<IRelationalTypeMappingSource>();
        using var command = new KingbaseCommand();

        var boolean = (KingbaseParameter)source.FindMapping(typeof(bool))!
            .CreateParameter(command, "@b", true);
        var integer = (KingbaseParameter)source.FindMapping(typeof(int))!
            .CreateParameter(command, "@i", 1);
        var text = (KingbaseParameter)source.FindMapping(typeof(string))!
            .CreateParameter(command, "@s", "x");
        var binary = (KingbaseParameter)source.FindMapping(typeof(byte[]))!
            .CreateParameter(command, "@bytes", new byte[] { 1 });
        var guid = (KingbaseParameter)source.FindMapping(typeof(Guid))!
            .CreateParameter(command, "@g", Guid.Empty);

        if (mode == KingbaseCompatibilityMode.Oracle)
        {
            Assert.Equal(KingbaseDbType.Boolean, boolean.KingbaseDbType);
            Assert.Equal(true, boolean.Value);
            Assert.Equal(KingbaseDbType.Integer, integer.KingbaseDbType);
            Assert.Equal(1, integer.Value);
            Assert.Equal(KingbaseDbType.Clob, text.KingbaseDbType);
            Assert.Equal(KingbaseDbType.Blob, binary.KingbaseDbType);
            Assert.Equal(KingbaseDbType.Char, guid.KingbaseDbType);
        }
        else
        {
            Assert.Equal(KingbaseDbType.Boolean, boolean.KingbaseDbType);
            Assert.Equal(KingbaseDbType.Integer, integer.KingbaseDbType);
            Assert.Equal(KingbaseDbType.Text, text.KingbaseDbType);
            Assert.Equal(KingbaseDbType.Bytea, binary.KingbaseDbType);
            Assert.Equal(KingbaseDbType.Uuid, guid.KingbaseDbType);
        }
    }

    [Fact]
    public void MySql_timestamp_literals_use_cast_for_in_list_compatibility()
    {
        using var context = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.MySql));
        var mapping = context.GetService<IRelationalTypeMappingSource>().FindMapping(typeof(DateTime))!;

        var literal = mapping.GenerateSqlLiteral(
            new DateTime(2024, 2, 29, 23, 59, 59, DateTimeKind.Unspecified));

        Assert.Equal(
            "CAST('2024-02-29 23:59:59.000000' AS timestamp(6) without time zone)",
            literal);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Null_parameters_carry_explicit_driver_types(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var source = context.GetService<IRelationalTypeMappingSource>();
        using var command = new KingbaseCommand();
        var types = new[]
        {
            typeof(bool), typeof(short), typeof(int), typeof(long), typeof(decimal),
            typeof(float), typeof(double), typeof(string), typeof(byte[]), typeof(Guid),
            typeof(DateOnly), typeof(TimeOnly), typeof(DateTime), typeof(DateTimeOffset), typeof(TimeSpan)
        };

        foreach (var type in types)
        {
            var parameter = (KingbaseParameter)source.FindMapping(type)!
                .CreateParameter(command, "@null_" + type.Name, (object?)null);
            Assert.IsType<DBNull>(parameter.Value);
            Assert.NotEqual((KingbaseDbType)0, parameter.KingbaseDbType);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void DateTimeOffset_parameters_are_normalized_to_utc(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var mapping = context.GetService<IRelationalTypeMappingSource>().FindMapping(typeof(DateTimeOffset))!;
        using var command = new KingbaseCommand();
        var input = new DateTimeOffset(2024, 2, 29, 20, 34, 56, TimeSpan.FromHours(8));

        var parameter = (KingbaseParameter)mapping.CreateParameter(command, "@instant", input);

        if (mode == KingbaseCompatibilityMode.MySql)
        {
            var actualDateTime = Assert.IsType<DateTime>(parameter.Value);
            Assert.Equal(DateTimeKind.Unspecified, actualDateTime.Kind);
            Assert.Equal(input.UtcDateTime, actualDateTime);
        }
        else
        {
            var actual = Assert.IsType<DateTimeOffset>(parameter.Value);
            Assert.Equal(TimeSpan.Zero, actual.Offset);
            Assert.Equal(input.UtcDateTime, actual.UtcDateTime);
        }
    }

    [Fact]
    public void SqlServer_temporal_literals_use_cast_because_typed_literals_are_rejected()
    {
        using var context = new TestContext(TestSupport.Options(KingbaseCompatibilityMode.SqlServer));
        var source = context.GetService<IRelationalTypeMappingSource>();

        Assert.Equal(
            "CAST('2024-02-29' AS date)",
            source.FindMapping(typeof(DateOnly))!.GenerateSqlLiteral(new DateOnly(2024, 2, 29)));
        Assert.Equal(
            "CAST('12:34:56.123000' AS time without time zone)",
            source.FindMapping(typeof(TimeOnly))!.GenerateSqlLiteral(new TimeOnly(12, 34, 56, 123)));
        Assert.Equal(
            "CAST('2024-02-29 12:34:56.123000' AS datetime2)",
            source.FindMapping(typeof(DateTime))!.GenerateSqlLiteral(
                new DateTime(2024, 2, 29, 12, 34, 56, 123, DateTimeKind.Unspecified)));
        Assert.Equal(
            "CAST('2024-02-29 12:34:56.123000+00' AS timestamptz)",
            source.FindMapping(typeof(DateTimeOffset))!.GenerateSqlLiteral(
                new DateTimeOffset(2024, 2, 29, 20, 34, 56, 123, TimeSpan.FromHours(8))));
        Assert.Equal(
            "CAST('1234000 microseconds' AS interval)",
            source.FindMapping(typeof(TimeSpan))!.GenerateSqlLiteral(TimeSpan.FromMilliseconds(1234)));
    }
}
