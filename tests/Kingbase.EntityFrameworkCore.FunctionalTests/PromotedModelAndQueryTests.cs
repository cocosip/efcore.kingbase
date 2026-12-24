using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class PromotedModelAndQueryTests
{
    private const string ConnectionString =
        "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false";

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql)]
    [InlineData(KingbaseCompatibilityMode.Oracle)]
    [InlineData(KingbaseCompatibilityMode.MySql)]
    [InlineData(KingbaseCompatibilityMode.SqlServer)]
    public void Named_query_filters_emit_names_and_honor_selective_and_all_disabling(
        KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<NamedFilterContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using var context = new NamedFilterContext(options) { CurrentTenant = 1 };

        var both = context.Rows.ToQueryString();
        Assert.Contains("Tenant", WhereClause(both), StringComparison.Ordinal);
        Assert.Contains("Active", WhereClause(both), StringComparison.Ordinal);

        var tenantOnly = context.Rows.IgnoreQueryFilters(["Active"]).ToQueryString();
        Assert.Contains("Tenant", WhereClause(tenantOnly), StringComparison.Ordinal);
        Assert.DoesNotContain("Active", WhereClause(tenantOnly), StringComparison.Ordinal);

        var activeOnly = context.Rows.IgnoreQueryFilters(["Tenant"]).ToQueryString();
        Assert.Contains("Active", WhereClause(activeOnly), StringComparison.Ordinal);
        Assert.DoesNotContain("Tenant", WhereClause(activeOnly), StringComparison.Ordinal);

        var unfiltered = context.Rows.IgnoreQueryFilters().ToQueryString();
        Assert.Equal(string.Empty, WhereClause(unfiltered));

        context.CurrentTenant = 2;
        Assert.NotEqual(both, context.Rows.ToQueryString());
    }

    private static string WhereClause(string sql)
    {
        var index = sql.IndexOf("WHERE", StringComparison.OrdinalIgnoreCase);
        return index < 0 ? string.Empty : sql[index..];
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql)]
    [InlineData(KingbaseCompatibilityMode.Oracle)]
    [InlineData(KingbaseCompatibilityMode.MySql)]
    [InlineData(KingbaseCompatibilityMode.SqlServer)]
    public void ToSqlQuery_keyless_mapping_is_query_only_and_has_no_table_ddl(KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<SqlQueryContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using var context = new SqlQueryContext(options);

        var sql = context.Rows.Where(row => row.Name == "alpha").ToQueryString();
        Assert.Contains("SELECT 1 AS \"Id\", 'alpha' AS \"Name\"", sql, StringComparison.Ordinal);
        var ddl = context.Database.GenerateCreateScript();
        Assert.DoesNotContain("CREATE TABLE", ddl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CREATE VIEW", ddl, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(
            () => context.Rows.Add(new SqlQueryRow { Id = 1, Name = "write" }));
    }

    [Theory]
    [InlineData(KingbaseCompatibilityMode.PostgreSql)]
    [InlineData(KingbaseCompatibilityMode.Oracle)]
    [InlineData(KingbaseCompatibilityMode.MySql)]
    [InlineData(KingbaseCompatibilityMode.SqlServer)]
    public void Model_annotation_rejects_mismatched_supplied_model_before_commands(
        KingbaseCompatibilityMode mode)
    {
        var options = new DbContextOptionsBuilder<SqlQueryContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .Options;
        using var context = new SqlQueryContext(options);
        Assert.Equal(
            mode.ToString(),
            context.Model.FindAnnotation("Kingbase:CompatibilityMode")?.Value);

        var wrongMode = mode == KingbaseCompatibilityMode.Oracle
            ? KingbaseCompatibilityMode.PostgreSql
            : KingbaseCompatibilityMode.Oracle;
        var wrongOptions = new DbContextOptionsBuilder<SqlQueryContext>()
            .UseKingbase(
                "Host=offline.invalid;Port=1;Database=test;Username=test;SSL Mode=Disable;Pooling=false;Compatibility Mode="
                    + wrongMode,
                wrongMode)
            .EnableKingbaseSchemaManagement("app")
            .UseModel(context.Model)
            .EnableServiceProviderCaching(false)
            .Options;

        var exception = Assert.Throws<InvalidOperationException>(
            () => new SqlQueryContext(wrongOptions));
        Assert.Contains("Compiled model", exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            $"generated for Kingbase compatibility mode '{mode}', but options select '{wrongMode}'",
            exception.Message,
            StringComparison.Ordinal);
    }

    private sealed class NamedFilterRow
    {
        public int Id { get; set; }
        public int Tenant { get; set; }
        public bool Active { get; set; }
    }

    private sealed class NamedFilterContext : DbContext
    {
        public NamedFilterContext(DbContextOptions<NamedFilterContext> options)
            : base(options)
        {
        }

        public int CurrentTenant { get; set; }

        public DbSet<NamedFilterRow> Rows => Set<NamedFilterRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<NamedFilterRow>()
                .HasQueryFilter("Tenant", row => row.Tenant == CurrentTenant)
                .HasQueryFilter("Active", row => row.Active);
    }

    private sealed class SqlQueryRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class SqlQueryContext : DbContext
    {
        public SqlQueryContext(DbContextOptions<SqlQueryContext> options)
            : base(options)
        {
        }

        public DbSet<SqlQueryRow> Rows => Set<SqlQueryRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<SqlQueryRow>()
                .HasNoKey()
                .ToTable(nameof(SqlQueryRow), table => table.ExcludeFromMigrations())
                .ToSqlQuery("SELECT 1 AS \"Id\", 'alpha' AS \"Name\"");
    }
}
