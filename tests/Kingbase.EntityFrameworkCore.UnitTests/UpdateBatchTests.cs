using Kingbase.EntityFrameworkCore.Update;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class UpdateBatchTests
{
    [Theory]
    [MemberData(nameof(Modes))]
    public void Batch_factory_creates_fresh_single_command_batches_by_default(KingbaseCompatibilityMode mode)
    {
        using var context = new TestContext(TestSupport.Options(mode));
        var factory = context.GetService<IModificationCommandBatchFactory>();

        Assert.IsType<KingbaseModificationCommandBatchFactory>(factory);
        var first = Assert.IsType<KingbaseModificationCommandBatch>(factory.Create());
        var second = Assert.IsType<KingbaseModificationCommandBatch>(factory.Create());
        Assert.Equal(1, first.MaxBatchSize);
        Assert.Equal(1, second.MaxBatchSize);
        Assert.NotSame(first, second);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Batch_factory_uses_the_opt_in_max_batch_size(KingbaseCompatibilityMode mode)
    {
        var builder = new DbContextOptionsBuilder<TestContext>()
            .UseKingbase(TestSupport.ConnectionString, mode)
            .EnableKingbaseBatching(3);
        using var context = new TestContext(builder.Options);
        var batch = Assert.IsType<KingbaseModificationCommandBatch>(
            context.GetService<IModificationCommandBatchFactory>().Create());
        Assert.Equal(3, batch.MaxBatchSize);
    }

    public static IEnumerable<object[]> Modes()
    {
        yield return [KingbaseCompatibilityMode.PostgreSql];
        yield return [KingbaseCompatibilityMode.Oracle];
        yield return [KingbaseCompatibilityMode.MySql];
        yield return [KingbaseCompatibilityMode.SqlServer];
    }
}
