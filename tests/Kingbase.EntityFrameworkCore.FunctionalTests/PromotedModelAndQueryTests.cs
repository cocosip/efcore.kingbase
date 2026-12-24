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
