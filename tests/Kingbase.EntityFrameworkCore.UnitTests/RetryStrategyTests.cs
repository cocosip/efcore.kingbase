using System.Data.Common;
using Kingbase.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class RetryStrategyTests
{
    [Fact]
    public void Retry_policy_allowlist_is_explicit_and_safe()
    {
        Assert.True(KingbaseRetryPolicy.IsRetryable(new StubDbException("40001")));
        Assert.True(KingbaseRetryPolicy.IsRetryable(new StubDbException("40P01")));
        Assert.True(KingbaseRetryPolicy.IsRetryable(new DbUpdateException("wrapped", new StubDbException("40001"))));
        Assert.False(KingbaseRetryPolicy.IsRetryable(new StubDbException("08006")));
        Assert.False(KingbaseRetryPolicy.IsRetryable(new StubDbException("23505")));
        Assert.False(KingbaseRetryPolicy.IsRetryable(new OperationCanceledException("cancel")));
        Assert.False(KingbaseRetryPolicy.IsRetryable(
            new OperationCanceledException("cancel", new StubDbException("40001"))));
        Assert.False(KingbaseRetryPolicy.IsRetryable(new TimeoutException("timeout")));

        var migrationFailure = new StubDbException("40001");
        KingbaseRetryPolicy.MarkNonRetryable(migrationFailure);
        Assert.False(KingbaseRetryPolicy.IsRetryable(migrationFailure));
        Assert.False(KingbaseRetryPolicy.IsRetryable(new DbUpdateException("wrapped", migrationFailure)));
    }

    [Fact]
    public void Retry_strategy_is_opt_in_and_bounded()
    {
        var defaultOptions = new DbContextOptionsBuilder<TestContext>()
            .UseKingbase(TestSupport.ConnectionString, KingbaseCompatibilityMode.PostgreSql)
            .Options;
        using (var defaultContext = new TestContext(defaultOptions))
        {
            Assert.IsNotType<KingbaseRetryExecutionStrategy>(
                defaultContext.Database.CreateExecutionStrategy());
        }

        var retryOptions = new DbContextOptionsBuilder<TestContext>()
            .UseKingbase(TestSupport.ConnectionString, KingbaseCompatibilityMode.PostgreSql)
            .EnableKingbaseRetryOnFailure(2, TimeSpan.Zero)
            .Options;
        using (var retryContext = new TestContext(retryOptions))
        {
            var strategy = Assert.IsType<KingbaseRetryExecutionStrategy>(
                retryContext.Database.CreateExecutionStrategy());
            Assert.Equal(2, strategy.MaxRetryCount);
            Assert.Equal(TimeSpan.Zero, strategy.MaxRetryDelay);
            Assert.True(strategy.RetriesOnFailure);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DbContextOptionsBuilder<TestContext>()
                .UseKingbase(TestSupport.ConnectionString, KingbaseCompatibilityMode.PostgreSql)
                .EnableKingbaseRetryOnFailure(0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DbContextOptionsBuilder<TestContext>()
                .UseKingbase(TestSupport.ConnectionString, KingbaseCompatibilityMode.PostgreSql)
                .EnableKingbaseRetryOnFailure(1, TimeSpan.FromSeconds(31)));
    }

    private sealed class StubDbException(string sqlState) : DbException("simulated SQLSTATE")
    {
        public override string? SqlState { get; } = sqlState;
    }
}
