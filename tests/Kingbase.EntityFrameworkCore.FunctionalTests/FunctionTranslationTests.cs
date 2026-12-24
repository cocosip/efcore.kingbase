namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class FunctionTranslationTests
{
    private const string ConnectionString =
        "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

    public static IEnumerable<object[]> Modes()
    {
        yield return new object[] { KingbaseCompatibilityMode.PostgreSql, "MAKE_INTERVAL", "TIMEZONE", "STRPOS" };
        yield return new object[] { KingbaseCompatibilityMode.Oracle, "NUMTOYMINTERVAL", "NUMTODSINTERVAL", "INSTR" };
        yield return new object[] { KingbaseCompatibilityMode.MySql, "TIMESTAMPADD", "LOCATE", "CAST(" };
        yield return new object[] { KingbaseCompatibilityMode.SqlServer, "DATEADD", "STRPOS", "SUBSTRING" };
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Supported_string_math_and_temporal_baseline_translates_for_every_mode(
        KingbaseCompatibilityMode mode,
        string expectedTemporalMarker,
        string expectedSecondTemporalMarker,
        string expectedStringMarker)
    {
        using var context = new QueryContext(new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, mode)
            .Options);
        const string needle = "ab";
        var query = context.Entities
            .Where(entity =>
                entity.Name.ToUpper().Contains(needle)
                && entity.Name.ToLower().StartsWith("a")
                && entity.Name.IndexOf("a") >= 0
                && !string.IsNullOrEmpty(entity.Name)
                && entity.Name.Length > 1
                && Math.Abs(entity.Amount) >= 0m
                && Math.Ceiling(entity.Amount) >= 0m
                && Math.Floor(entity.Amount) >= 0m
                && Math.Truncate(entity.Amount) >= 0m
                && Math.Pow((double)entity.Amount, 2) >= 0d
                && Math.Sqrt((double)entity.Amount) >= 0d
                && Math.Round(entity.Amount) >= 0m
                && entity.CreatedAt.AddYears(1).Year > 0
                && entity.CreatedAt.AddMonths(1).Month > 0
                && entity.CreatedAt.AddDays(1).Day > 0
                && entity.CreatedAt.AddHours(1).Hour >= 0
                && entity.CreatedAt.AddMinutes(1).Minute >= 0
                && entity.CreatedAt.AddSeconds(1).Second >= 0
                && entity.Day.AddYears(1).Year > 0
                && entity.Day.AddMonths(1).Month > 0
                && entity.Day.AddDays(1).Day > 0
                && entity.Time.AddHours(1).Hour >= 0
                && entity.Time.AddMinutes(1).Minute >= 0
                && entity.UpdatedAt!.Value.AddDays(1).Day > 0);
        if (mode != KingbaseCompatibilityMode.Oracle)
        {
            query = query.Where(entity =>
                entity.Name.Trim().EndsWith("b")
                && entity.Name.TrimStart() != ""
                && entity.Name.TrimEnd() != ""
                && entity.Name.Replace("a", "b") != ""
                && entity.Name.Substring(1) != ""
                && entity.Name.Substring(1, 2) != "");
        }

        var sql = query.ToQueryString();

        Assert.Contains("SELECT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedTemporalMarker, sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedSecondTemporalMarker, sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedStringMarker, sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ABS", sql, StringComparison.OrdinalIgnoreCase);
        Assert.True(
            sql.Contains("POWER", StringComparison.OrdinalIgnoreCase)
                || sql.Contains("POW", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("SQRT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ROUND", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WHERE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unlisted_math_overloads_fail_translation_instead_of_evaluating_client_side()
    {
        using var context = new QueryContext(new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, KingbaseCompatibilityMode.PostgreSql)
            .Options);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            context.Entities.Where(entity => Math.Round((double)entity.Amount, 2) > 0d).ToQueryString());

        Assert.Contains("could not be translated", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SqlServer_IsNullOrEmpty_uses_character_length_to_preserve_whitespace()
    {
        using var context = new QueryContext(new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, KingbaseCompatibilityMode.SqlServer)
            .Options);

        var sql = context.Entities.Where(entity => string.IsNullOrEmpty(entity.Name)).ToQueryString();

        Assert.Contains("CHAR_LENGTH(", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Oracle_empty_result_string_transforms_fail_translation_in_predicates()
    {
        using var context = new QueryContext(new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, KingbaseCompatibilityMode.Oracle)
            .Options);

        foreach (var query in new Func<IQueryable<QueryEntity>>[]
        {
            () => context.Entities.Where(entity => entity.Name.Trim() == "x"),
            () => context.Entities.Where(entity => entity.Name.TrimStart() == "x"),
            () => context.Entities.Where(entity => entity.Name.TrimEnd() == "x"),
            () => context.Entities.Where(entity => entity.Name.Replace("a", "b") == "x"),
            () => context.Entities.Where(entity => entity.Name.Substring(1) == "x"),
            () => context.Entities.Where(entity => entity.Name.Substring(1, 2) == "x")
        })
        {
            var exception = Assert.Throws<InvalidOperationException>(() => query().ToQueryString());
            Assert.Contains("could not be translated", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
    }
}
