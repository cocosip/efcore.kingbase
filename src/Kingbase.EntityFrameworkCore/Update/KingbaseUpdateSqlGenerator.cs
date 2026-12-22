using System.Text;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.Update;

internal sealed class KingbaseUpdateSqlGenerator : UpdateSqlGenerator
{
    public KingbaseUpdateSqlGenerator(UpdateSqlGeneratorDependencies dependencies)
        : base(dependencies)
    {
    }

    protected override ResultSetMapping AppendUpdateReturningOperation(
        StringBuilder commandStringBuilder,
        IReadOnlyModificationCommand command,
        int commandPosition,
        out bool requiresTransaction)
    {
        // Non-tracked migration data operations execute inside idempotent DO blocks where
        // RETURNING 1 is not accepted; regular entity commands keep RETURNING 1 for
        // affected-row and concurrency checks in every compatibility mode.
        if (command.Table is null)
        {
            var reads = command.ColumnModifications.Where(modification => modification.IsRead).ToList();
            if (reads.Count == 0)
            {
                var writes = command.ColumnModifications.Where(modification => modification.IsWrite).ToList();
                var conditions = command.ColumnModifications.Where(modification => modification.IsCondition).ToList();
                AppendUpdateCommand(
                    commandStringBuilder,
                    command.TableName,
                    command.Schema,
                    writes,
                    reads,
                    conditions,
                    appendReturningOneClause: false);
                requiresTransaction = false;
                return ResultSetMapping.NoResults;
            }
        }

        return base.AppendUpdateReturningOperation(commandStringBuilder, command, commandPosition, out requiresTransaction);
    }

    protected override ResultSetMapping AppendDeleteReturningOperation(
        StringBuilder commandStringBuilder,
        IReadOnlyModificationCommand command,
        int commandPosition,
        out bool requiresTransaction)
    {
        // See AppendUpdateReturningOperation for the non-tracked migration data path.
        if (command.Table is null)
        {
            var reads = command.ColumnModifications.Where(modification => modification.IsRead).ToList();
            if (reads.Count == 0)
            {
                var conditions = command.ColumnModifications.Where(modification => modification.IsCondition).ToList();
                AppendDeleteCommand(
                    commandStringBuilder,
                    command.TableName,
                    command.Schema,
                    reads,
                    conditions,
                    appendReturningOneClause: false);
                requiresTransaction = false;
                return ResultSetMapping.NoResults;
            }
        }

        return base.AppendDeleteReturningOperation(commandStringBuilder, command, commandPosition, out requiresTransaction);
    }

}
