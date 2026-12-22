using System.Text;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.Update;

internal sealed class KingbaseUpdateSqlGenerator : UpdateSqlGenerator
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseUpdateSqlGenerator(
        UpdateSqlGeneratorDependencies dependencies,
        KingbaseCompatibilityMode mode)
        : base(dependencies)
    {
        _mode = mode;
    }

    public override ResultSetMapping AppendInsertReturningOperation(
        StringBuilder commandStringBuilder,
        IReadOnlyModificationCommand command,
        int commandPosition,
        out bool requiresTransaction)
    {
        if (_mode is KingbaseCompatibilityMode.Oracle or KingbaseCompatibilityMode.MySql)
        {
            var reads = command.ColumnModifications.Where(modification => modification.IsRead).ToList();
            if (reads.Count == 0)
            {
                var writes = command.ColumnModifications.Where(modification => modification.IsWrite).ToList();
                AppendInsertCommand(commandStringBuilder, command.TableName, command.Schema, writes, reads);
                requiresTransaction = false;
                return ResultSetMapping.NoResults;
            }
        }

        return base.AppendInsertReturningOperation(commandStringBuilder, command, commandPosition, out requiresTransaction);
    }

    protected override ResultSetMapping AppendUpdateReturningOperation(
        StringBuilder commandStringBuilder,
        IReadOnlyModificationCommand command,
        int commandPosition,
        out bool requiresTransaction)
    {
        if (_mode is KingbaseCompatibilityMode.Oracle or KingbaseCompatibilityMode.MySql
            || command.Table is null)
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
        if (_mode is KingbaseCompatibilityMode.Oracle or KingbaseCompatibilityMode.MySql
            || command.Table is null)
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
