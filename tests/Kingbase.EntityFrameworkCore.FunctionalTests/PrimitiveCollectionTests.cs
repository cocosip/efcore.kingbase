namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class PrimitiveCollectionTests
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
    public void Scalar_Contains_arrays_expand_to_multiple_parameters_for_element_profiles(
        KingbaseCompatibilityMode mode)
    {
        using var context = new QueryContext(new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, mode)
            .Options);
        var ids = new[] { 1, 2 };
        var names = new[] { "a", "b" };
        var guids = new[] { Guid.Empty, Guid.Parse("11111111-2222-3333-4444-555555555555") };
        var days = new[] { new DateOnly(2024, 2, 29), new DateOnly(2024, 3, 1) };
        var amounts = new[] { 1.25m, 2.50m };
        var instants = new[]
        {
            new DateTimeOffset(2024, 2, 29, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var timestamps = new[]
        {
            new DateTime(2024, 2, 29, 0, 0, 0, DateTimeKind.Unspecified),
            new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Unspecified)
        };

        var sql = context.Entities
            .Where(entity => ids.Contains(entity.Id)
                && names.Contains(entity.Name)
                && guids.Contains(entity.Uid)
                && days.Contains(entity.Day)
                && amounts.Contains(entity.Amount)
                && instants.Contains(entity.UpdatedAt!.Value)
                && timestamps.Contains(entity.CreatedAt))
            .ToQueryString();

        Assert.Contains("WHERE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(" IN (", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ANY(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("= ANY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ARRAY[", sql, StringComparison.OrdinalIgnoreCase);
        // EF Core 9 inlines DateOnly/DateTimeOffset collection constants with typed CAST literals on
        // SQL Server; parameters themselves must stay uncast and collections must not become arrays.
        Assert.DoesNotContain("CAST(@", sql, StringComparison.OrdinalIgnoreCase);
        if (mode == KingbaseCompatibilityMode.MySql)
        {
            Assert.Contains(
                "CAST('2024-02-29 00:00:00.000000' AS timestamp(6) without time zone)",
                sql,
                StringComparison.Ordinal);
            Assert.DoesNotContain("TIMESTAMP '", sql, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Forced_collection_array_parameter_is_rejected_for_every_mode(KingbaseCompatibilityMode mode)
    {
        using var context = new QueryContext(new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, mode)
            .Options);
        var ids = new[] { 1, 2 };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            context.Entities.Where(entity => EF.Parameter(ids).Contains(entity.Id)).ToQueryString());

        Assert.Contains("translated", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
