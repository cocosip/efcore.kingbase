using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using Microsoft.EntityFrameworkCore.Storage;
using Kingbase.EntityFrameworkCore.Storage;

#pragma warning disable EF1001 // Decorates EF's migration command executor to enforce the provider's no-retry contract for migrations; re-review each EF major.
namespace Kingbase.EntityFrameworkCore.Migrations;

internal sealed class KingbaseMigrationCommandExecutor : MigrationCommandExecutor
{
    public override void ExecuteNonQuery(
        IEnumerable<MigrationCommand> migrationCommands,
        IRelationalConnection connection)
    {
        try
        {
            base.ExecuteNonQuery(migrationCommands, connection);
        }
        catch (Exception exception)
        {
            KingbaseRetryPolicy.MarkNonRetryable(exception);
            throw;
        }
    }

    public override async Task ExecuteNonQueryAsync(
        IEnumerable<MigrationCommand> migrationCommands,
        IRelationalConnection connection,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await base.ExecuteNonQueryAsync(migrationCommands, connection, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            KingbaseRetryPolicy.MarkNonRetryable(exception);
            throw;
        }
    }
}
#pragma warning restore EF1001
