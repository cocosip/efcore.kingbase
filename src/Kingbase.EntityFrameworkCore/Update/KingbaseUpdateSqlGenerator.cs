using System.Data;
using System.Text;
using Kingbase.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.Update;

internal sealed class KingbaseUpdateSqlGenerator : UpdateSqlGenerator
{
    public KingbaseUpdateSqlGenerator(UpdateSqlGeneratorDependencies dependencies)
        : base(dependencies)
    {
    }

    public override void AppendObtainNextSequenceValueOperation(
        StringBuilder commandStringBuilder,
        string name,
        string? schema)
    {
        var qualified = new StringBuilder();
        SqlGenerationHelper.DelimitIdentifier(qualified, name, schema);
        commandStringBuilder
            .Append("nextval('")
            .Append(qualified.ToString().Replace("'", "''", StringComparison.Ordinal))
            .Append("')");
    }

    public override ResultSetMapping AppendInsertReturningOperation(
        StringBuilder commandStringBuilder,
        IReadOnlyModificationCommand command,
        int commandPosition,
        out bool requiresTransaction)
    {
        if (command.StoreStoredProcedure is not null)
        {
            return AppendStoredProcedureCall(
                commandStringBuilder,
                command,
                commandPosition,
                out requiresTransaction);
        }

        return base.AppendInsertReturningOperation(commandStringBuilder, command, commandPosition, out requiresTransaction);
    }

    protected override ResultSetMapping AppendUpdateReturningOperation(
        StringBuilder commandStringBuilder,
        IReadOnlyModificationCommand command,
        int commandPosition,
        out bool requiresTransaction)
    {
        if (command.StoreStoredProcedure is not null)
        {
            return AppendStoredProcedureCall(
                commandStringBuilder,
                command,
                commandPosition,
                out requiresTransaction);
        }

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
        if (command.StoreStoredProcedure is not null)
        {
            return AppendStoredProcedureCall(
                commandStringBuilder,
                command,
                commandPosition,
                out requiresTransaction);
        }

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

    public override ResultSetMapping AppendStoredProcedureCall(
        StringBuilder commandStringBuilder,
        IReadOnlyModificationCommand command,
        int commandPosition,
        out bool requiresTransaction)
    {
        var procedure = command.StoreStoredProcedure!;
        var needsStoredProcedureCommand = procedure.ReturnValue is not null
            || procedure.ResultColumns.Any()
            || procedure.Parameters.Any(parameter => parameter.Direction != ParameterDirection.Input);
        if (needsStoredProcedureCommand)
        {
        commandStringBuilder.Append(KingbaseRelationalCommand.StoredProcedureMarker);
        foreach (var modification in command.ColumnModifications)
        {
            if (modification.Column is IStoreStoredProcedureParameter parameter
                && modification.ParameterName is { } runtimeName
                && !string.Equals(runtimeName, parameter.Name, StringComparison.Ordinal))
            {
                commandStringBuilder
                    .Append(Uri.EscapeDataString(runtimeName))
                    .Append('=')
                    .Append(Uri.EscapeDataString(parameter.Name))
                    .Append(';');
            }
        }
        commandStringBuilder.Append("*/ ");
        }
        return base.AppendStoredProcedureCall(commandStringBuilder, command, commandPosition, out requiresTransaction);
    }

}
