using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class QueryEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid Uid { get; set; }
    public byte[] Payload { get; set; } = [];
    public ulong Count { get; set; }
    public DateOnly Day { get; set; }
    public TimeOnly Time { get; set; }
    public TimeSpan Duration { get; set; }
}

public sealed class QueryContext : DbContext
{
    public QueryContext(DbContextOptions<QueryContext> options)
        : base(options)
    {
    }

    public DbSet<QueryEntity> Entities => Set<QueryEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<QueryEntity>(entity =>
        {
            entity.ToTable(table => table.HasComment("Query test entities"));
            entity.Property(value => value.Name).HasMaxLength(100).HasComment("Display name");
            entity.Property(value => value.Amount).HasPrecision(18, 2);
            entity.Property(value => value.Active).HasDefaultValue(true);
        });
    }
}

public sealed class QueryGenerationTests
{
    private const string ConnectionString =
        "Host=localhost;Port=54321;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

    private static QueryContext Create(KingbaseCompatibilityMode mode)
        => new(new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, mode)
            .Options);

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql, "\"Mixed Name\"", "\"a\"\"b\"", "\"select\"", "\"名称\"")]
    [InlineData(KingbaseCompatibilityMode.Oracle, "\"Mixed Name\"", "\"a\"\"b\"", "\"select\"", "\"名称\"")]
    [InlineData(KingbaseCompatibilityMode.MySql, "`Mixed Name`", "`a``b`", "`select`", "`名称`")]
    [InlineData(KingbaseCompatibilityMode.SqlServer, "[Mixed Name]", "[a]]b]", "[select]", "[名称]")]
    public void Identifier_quoting_escapes_delimiters_and_preserves_spaces_reserved_words_and_unicode(
        KingbaseCompatibilityMode mode,
        string expectedMixed,
        string expectedEmbedded,
        string expectedReserved,
        string expectedUnicode)
    {
        using var context = Create(mode);
        var helper = context.GetService<ISqlGenerationHelper>();

        Assert.Equal(expectedMixed, helper.DelimitIdentifier("Mixed Name"));
        Assert.Equal(expectedEmbedded, helper.DelimitIdentifier(mode == KingbaseCompatibilityMode.PostgreSql
            || mode == KingbaseCompatibilityMode.Oracle
            ? "a\"b"
            : mode == KingbaseCompatibilityMode.MySql ? "a`b" : "a]b"));
        Assert.Equal(expectedReserved, helper.DelimitIdentifier("select"));
        Assert.Equal(expectedUnicode, helper.DelimitIdentifier("名称"));
        Assert.Equal(
            helper.DelimitIdentifier("app") + "." + helper.DelimitIdentifier("Mixed Name"),
            helper.DelimitIdentifier("Mixed Name", "app"));
        Assert.Throws<ArgumentException>(() => helper.DelimitIdentifier("bad\0name"));
    }

    [Fact]
    public void PostgreSql_query_uses_double_quotes_position_functions_and_limit()
    {
        using var context = Create(KingbaseCompatibilityMode.PostgreSql);
        var sql = context.Entities
            .Where(e => e.Name.Contains("x") && e.Name.StartsWith("a") && e.Name.EndsWith("b") && e.Name.Length > 2)
            .OrderBy(e => e.Id)
            .Skip(5)
            .Take(10)
            .ToQueryString();

        Assert.Contains("\"Entities\"", sql, StringComparison.Ordinal);
        Assert.Contains("STRPOS", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CHAR_LENGTH", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OFFSET", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MySql_query_uses_backticks_locate_and_limit()
    {
        using var context = Create(KingbaseCompatibilityMode.MySql);
        var sql = context.Entities
            .Where(e => e.Name.Contains("x") && e.Name.StartsWith("a") && e.Name.Length > 2)
            .Skip(3)
            .Take(4)
            .ToQueryString();

        Assert.Contains("`Entities`", sql, StringComparison.Ordinal);
        Assert.Contains("LOCATE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CHAR_LENGTH", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sql, StringComparison.OrdinalIgnoreCase);

        var backslashSql = context.Entities
            .Where(e => e.Name.Contains("\\"))
            .ToQueryString();
        Assert.Contains("LOCATE(E'\\\\',", backslashSql, StringComparison.Ordinal);
    }

    [Fact]
    public void MySql_offset_only_paging_includes_the_required_limit_clause()
    {
        using var context = Create(KingbaseCompatibilityMode.MySql);
        var sql = context.Entities.OrderBy(entity => entity.Id).Skip(5).ToQueryString();

        Assert.Contains("LIMIT 9223372036854775807", sql, StringComparison.Ordinal);
        Assert.Contains("OFFSET ", sql, StringComparison.Ordinal);
        Assert.True(
        sql.IndexOf("LIMIT 9223372036854775807", StringComparison.Ordinal)
                < sql.IndexOf("OFFSET ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql)]
    [InlineData(KingbaseCompatibilityMode.Oracle)]
    [InlineData(KingbaseCompatibilityMode.MySql)]
    [InlineData(KingbaseCompatibilityMode.SqlServer)]
    public void Parameter_names_are_normalized_for_driver_grammar(KingbaseCompatibilityMode mode)
    {
        using var context = Create(mode);
        var helper = context.GetService<ISqlGenerationHelper>();

        Assert.Equal("@__p_0", helper.GenerateParameterName("__p_0"));
        Assert.Equal("@p0", helper.GenerateParameterName("@p0"));

        var normalized = helper.GenerateParameterName("8__locals1_parent_Id");
        Assert.StartsWith("@", normalized, StringComparison.Ordinal);
        Assert.True(normalized.Skip(1).All(
            character => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'));
        Assert.NotEqual('8', normalized[1]);
        var builder = new System.Text.StringBuilder();
        helper.GenerateParameterName(builder, "8__locals1_parent_Id");
        Assert.Equal(normalized, builder.ToString());

        var unicode = helper.GenerateParameterName("名称");
        Assert.Matches("^@[A-Za-z_][A-Za-z0-9_]*$", unicode);
        Assert.NotEqual(unicode, helper.GenerateParameterName("其它"));
    }

    [Fact]
    public void Oracle_query_uses_double_quotes_instr_and_ansi_pagination()
    {
        using var context = Create(KingbaseCompatibilityMode.Oracle);
        var sql = context.Entities
            .Where(e => e.Name.Contains("x") && e.Name.StartsWith("a"))
            .Skip(3)
            .Take(4)
            .ToQueryString();

        Assert.Contains("\"Entities\"", sql, StringComparison.Ordinal);
        Assert.Contains("INSTR", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OFFSET", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("FETCH NEXT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LIMIT", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SqlServer_query_uses_brackets_strpos_and_ansi_pagination()
    {
        using var context = Create(KingbaseCompatibilityMode.SqlServer);
        var sql = context.Entities
            .Where(e => e.Name.Contains("x") && e.Name.StartsWith("a"))
            .Take(4)
            .ToQueryString();

        Assert.Contains("[Entities]", sql, StringComparison.Ordinal);
        Assert.Contains("STRPOS", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OFFSET 0 ROWS FETCH NEXT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY (SELECT 1)", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("LIMIT", sql, StringComparison.OrdinalIgnoreCase);

        var orderedSql = context.Entities.OrderBy(entity => entity.Id).Take(4).ToQueryString();
        Assert.DoesNotContain("ORDER BY (SELECT 1)", orderedSql, StringComparison.Ordinal);
    }

    [Fact]
    public void Math_and_temporal_translation_works_in_PostgreSql_mode()
    {
        using var context = Create(KingbaseCompatibilityMode.PostgreSql);
        var sql = context.Entities
            .Where(e => Math.Abs(e.Amount) > 1m
                && Math.Round(e.Amount) > 2m
                && e.CreatedAt.Year == 2024
                && e.UpdatedAt!.Value.Month == 3
                && e.Day.Year == 2024
                && e.Time.Hour == 10
                && e.CreatedAt.AddDays(2).Day > 1)
            .ToQueryString();

        Assert.Contains("ABS", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ROUND", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("MAKE_INTERVAL", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DATE_PART", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Primitive_collection_contains_uses_scalar_in_parameters_not_native_arrays()
    {
        using var context = Create(KingbaseCompatibilityMode.PostgreSql);
        var ids = new[] { 1, 2, 3 };

        var sql = context.Entities.Where(entity => ids.Contains(entity.Id)).ToQueryString();

        Assert.Contains(" IN (", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ARRAY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UNNEST", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Like_translation_is_available_through_ef_functions()
    {
        using var context = Create(KingbaseCompatibilityMode.PostgreSql);

        var sql = context.Entities.Where(entity => EF.Functions.Like(entity.Name, "%a\\%b%")).ToQueryString();

        Assert.Contains("LIKE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Forced_collection_parameter_mode_fails_instead_of_emitting_native_array_sql()
    {
        using var context = Create(KingbaseCompatibilityMode.PostgreSql);
        var ids = new[] { 1, 2, 3 };

        var exception = Assert.ThrowsAny<InvalidOperationException>(() =>
            context.Entities.Where(entity => EF.Parameter(ids).Contains(entity.Id)).ToQueryString());

        Assert.Contains("translate", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SqlServer_single_argument_substring_uses_character_length_instead_of_int_max()
    {
        using var context = Create(KingbaseCompatibilityMode.SqlServer);

        var sql = context.Entities.Select(entity => entity.Name.Substring(1)).ToQueryString();

        Assert.Contains("SUBSTRING", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CHAR_LENGTH(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("2147483647", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void MySql_integer_projection_arithmetic_is_cast_to_int()
    {
        using var context = Create(KingbaseCompatibilityMode.MySql);

        var sql = context.Entities.Select(entity => entity.Id - 1).ToQueryString();

        Assert.Contains("CAST(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(" AS int)", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Null_comparisons_use_is_null_and_never_eq_null()
    {
        using var context = Create(KingbaseCompatibilityMode.PostgreSql);

        var nullSql = context.Entities.Where(entity => entity.UpdatedAt == null).ToQueryString();
        var notNullSql = context.Entities.Where(entity => entity.UpdatedAt != null).ToQueryString();

        Assert.Contains("IS NULL", nullSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IS NOT NULL", notNullSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("= NULL", nullSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("= NULL", notNullSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SqlServer_string_equality_checks_character_length_for_trailing_spaces()
    {
        using var context = Create(KingbaseCompatibilityMode.SqlServer);

        var equalSql = context.Entities.Where(entity => entity.Name == "a ").ToQueryString();
        var notEqualSql = context.Entities.Where(entity => entity.Name != "a ").ToQueryString();

        Assert.Contains("CHAR_LENGTH(", equalSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(" = CHAR_LENGTH(", equalSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NOT (", notEqualSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CHAR_LENGTH(", notEqualSql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.MySql, "int")]
    [InlineData(KingbaseCompatibilityMode.Oracle, "integer")]
    public void MySql_and_Oracle_integer_division_truncate_to_int(
        KingbaseCompatibilityMode mode,
        string targetType)
    {
        using var context = Create(mode);

        var sql = context.Entities.Select(entity => entity.Id / 2).ToQueryString();

        Assert.Contains("CAST(TRUNC(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(") AS " + targetType + ")", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql)]
    [InlineData(KingbaseCompatibilityMode.Oracle)]
    [InlineData(KingbaseCompatibilityMode.MySql)]
    [InlineData(KingbaseCompatibilityMode.SqlServer)]
    public void Aggregate_integer_sum_is_cast_to_int_and_sqlserver_long_count_to_bigint(
        KingbaseCompatibilityMode mode)
    {
        using var context = Create(mode);

        var sql = context.Entities
            .GroupBy(entity => entity.Active)
            .Select(group => new { Sum = group.Sum(entity => entity.Id), LongCount = group.LongCount() })
            .ToQueryString();

        Assert.Contains("CAST(SUM(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(" AS int)", sql, StringComparison.OrdinalIgnoreCase);
        if (mode == KingbaseCompatibilityMode.SqlServer)
        {
            Assert.Contains(" AS bigint)", sql, StringComparison.OrdinalIgnoreCase);
        }
    }
}
