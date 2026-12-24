using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class QueryCompilationContextTests
{
    public static IEnumerable<object[]> Modes()
    {
        yield return new object[] { KingbaseCompatibilityMode.PostgreSql };
        yield return new object[] { KingbaseCompatibilityMode.Oracle };
        yield return new object[] { KingbaseCompatibilityMode.MySql };
        yield return new object[] { KingbaseCompatibilityMode.SqlServer };
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Query_compilation_context_buffers_results_for_split_queries(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var factory = context.GetService<IQueryCompilationContextFactory>();

        Assert.True(factory.Create(async: false).IsBuffering);
        Assert.True(factory.Create(async: true).IsBuffering);
    }
}
