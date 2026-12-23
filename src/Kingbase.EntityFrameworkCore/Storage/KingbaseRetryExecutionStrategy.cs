using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

internal static class KingbaseRetryPolicy
{
    // Explicit allowlist: only server-confirmed aborted transactions are safe to replay.
    // Connection loss, timeouts and unknown commit outcomes are deliberately excluded.
    private static readonly HashSet<string> RetryableSqlStates =
        new(StringComparer.Ordinal) { "40001", "40P01" };

    private static readonly ConditionalWeakTable<Exception, object> NonRetryableFailures = new();

    internal static void MarkNonRetryable(Exception exception)
        => NonRetryableFailures.GetValue(exception, static _ => new object());

    internal static bool IsRetryable(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (NonRetryableFailures.TryGetValue(current, out _))
            {
                return false;
            }

            if (current is OperationCanceledException)
            {
                return false;
            }

            if (current is DbException { SqlState: { } sqlState } && RetryableSqlStates.Contains(sqlState))
            {
                return true;
            }
        }

        return false;
    }
}

internal sealed class KingbaseRetryExecutionStrategy : ExecutionStrategy
{
    public KingbaseRetryExecutionStrategy(
        ExecutionStrategyDependencies dependencies,
        int maxRetryCount,
        TimeSpan maxRetryDelay)
        : base(dependencies, maxRetryCount, maxRetryDelay)
    {
    }

    protected override bool ShouldRetryOn(Exception exception)
        => KingbaseRetryPolicy.IsRetryable(exception);
}

internal sealed class KingbaseExecutionStrategyFactory : IExecutionStrategyFactory
{
    private readonly ExecutionStrategyDependencies _dependencies;

    public KingbaseExecutionStrategyFactory(ExecutionStrategyDependencies dependencies)
        => _dependencies = dependencies;

    public IExecutionStrategy Create()
    {
        var extension = _dependencies.Options.Extensions
            .OfType<Internal.KingbaseOptionsExtension>()
            .FirstOrDefault();
        if (extension is { RetryMaxCount: > 0 })
        {
            return new KingbaseRetryExecutionStrategy(
                _dependencies,
                extension.RetryMaxCount,
                extension.RetryMaxDelay);
        }

        return new NonRetryingExecutionStrategy(_dependencies);
    }
}
