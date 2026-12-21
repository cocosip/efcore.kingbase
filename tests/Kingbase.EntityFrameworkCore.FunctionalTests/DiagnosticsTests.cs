using Microsoft.Extensions.Logging;

namespace Kingbase.EntityFrameworkCore.FunctionalTests;

public sealed class DiagnosticsTests
{
    private const string Secret = "kingbase-top-secret";
    private const string ConnectionString =
        "Host=does-not-exist.invalid;Port=1;Database=test;Username=test;Password=" + Secret
        + ";SSL Mode=Disable;Pooling=false";

    public static IEnumerable<object[]> Modes()
    {
        yield return new object[] { KingbaseCompatibilityMode.PostgreSql };
        yield return new object[] { KingbaseCompatibilityMode.Oracle };
        yield return new object[] { KingbaseCompatibilityMode.MySql };
        yield return new object[] { KingbaseCompatibilityMode.SqlServer };
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Default_logging_and_query_tags_do_not_expose_connection_secrets(
        KingbaseCompatibilityMode mode)
    {
        var logs = new List<string>();
        var options = new DbContextOptionsBuilder<QueryContext>()
            .UseKingbase(ConnectionString, mode)
            .EnableKingbaseSchemaManagement("app")
            .LogTo(logs.Add, LogLevel.Trace)
            .Options;

        using var context = new QueryContext(options);
        _ = context.Model;
        var script = context.Database.GenerateCreateScript();
        var sql = context.Entities
            .TagWith("kingbase-diagnostics-tag")
            .Where(entity => entity.Id > 0)
            .ToQueryString();

        Assert.Contains("kingbase-diagnostics-tag", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE", script, StringComparison.OrdinalIgnoreCase);
        var combined = string.Join(Environment.NewLine, logs);
        Assert.DoesNotContain(Secret, combined, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password=", combined, StringComparison.OrdinalIgnoreCase);
    }
}
