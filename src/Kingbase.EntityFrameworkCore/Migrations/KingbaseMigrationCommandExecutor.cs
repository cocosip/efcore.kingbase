using System.Data;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using Microsoft.EntityFrameworkCore.Storage;
using Kingbase.EntityFrameworkCore.Storage;

#pragma warning disable EF1001 // Decorates EF's migration command executor to enforce the provider's no-retry contract for migrations; re-review each EF major.
namespace Kingbase.EntityFrameworkCore.Migrations;

internal sealed class KingbaseMigrationCommandExecutor(IExecutionStrategy executionStrategy)
    : MigrationCommandExecutor(executionStrategy)
{
    public override int ExecuteNonQuery(
        IReadOnlyList<MigrationCommand> migrationCommands,
        IRelationalConnection connection,
        MigrationExecutionState executionState,
        bool commitTransaction,
        IsolationLevel? isolationLevel = null)
    {
        try
        {
            return base.ExecuteNonQuery(
                migrationCommands,
                connection,
                executionState,
                commitTransaction,
                isolationLevel);
        }
        catch (Exception exception)
        {
            KingbaseRetryPolicy.MarkNonRetryable(exception);
            throw;
        }
    }

    public override async Task<int> ExecuteNonQueryAsync(
        IReadOnlyList<MigrationCommand> migrationCommands,
        IRelationalConnection connection,
        MigrationExecutionState executionState,
        bool commitTransaction,
        IsolationLevel? isolationLevel = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.ExecuteNonQueryAsync(
                migrationCommands,
                connection,
                executionState,
                commitTransaction,
                isolationLevel,
                cancellationToken);
        }
        catch (Exception exception)
        {
            KingbaseRetryPolicy.MarkNonRetryable(exception);
            throw;
        }
    }
}
#pragma warning restore EF1001
