using Kingbase.EntityFrameworkCore.Update;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class UpdateBatchTests
{
    [Theory]
    [MemberData(nameof(Modes))]
    public void Batch_factory_creates_fresh_single_command_batches(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var factory = context.GetService<IModificationCommandBatchFactory>();

        Assert.IsType<KingbaseModificationCommandBatchFactory>(factory);
        var first = factory.Create();
        var second = factory.Create();
        Assert.IsAssignableFrom<SingularModificationCommandBatch>(first);
        Assert.IsAssignableFrom<SingularModificationCommandBatch>(second);
        Assert.NotSame(first, second);
    }

    public static IEnumerable<object[]> Modes()
    {
        yield return [KingbaseCompatibilityMode.PostgreSql];
        yield return [KingbaseCompatibilityMode.Oracle];
        yield return [KingbaseCompatibilityMode.MySql];
        yield return [KingbaseCompatibilityMode.SqlServer];
    }
}
