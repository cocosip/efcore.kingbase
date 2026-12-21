using System.Text;
using Microsoft.EntityFrameworkCore.Metadata;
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
        if (_mode is KingbaseCompatibilityMode.Oracle or KingbaseCompatibilityMode.MySql)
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
        if (_mode is KingbaseCompatibilityMode.Oracle or KingbaseCompatibilityMode.MySql)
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

    protected override void AppendReturningClause(
        StringBuilder commandStringBuilder,
        IReadOnlyList<IColumnModification> operations,
        string? additionalValues = null)
    {
        if (_mode != KingbaseCompatibilityMode.Oracle || operations.All(operation => !IsOracleIdentityReadback(operation)))
        {
            base.AppendReturningClause(commandStringBuilder, operations, additionalValues);
            return;
        }

        if (operations.Count == 0 && additionalValues is null)
        {
            return;
        }

        commandStringBuilder.AppendLine().Append("RETURNING ");
        for (var index = 0; index < operations.Count; index++)
        {
            if (index > 0)
            {
                commandStringBuilder.Append(", ");
            }

            var operation = operations[index];
            if (IsOracleIdentityReadback(operation))
            {
                commandStringBuilder.Append("CAST(");
                SqlGenerationHelper.DelimitIdentifier(commandStringBuilder, operation.ColumnName);
                commandStringBuilder.Append(" AS number)");
            }
            else
            {
                SqlGenerationHelper.DelimitIdentifier(commandStringBuilder, operation.ColumnName);
            }
        }

        if (additionalValues is not null)
        {
            if (operations.Count > 0)
            {
                commandStringBuilder.Append(", ");
            }

            commandStringBuilder.Append(additionalValues);
        }
    }

    private static bool IsOracleIdentityReadback(IColumnModification operation)
        => operation.IsKey
            && operation.Property?.ValueGenerated == ValueGenerated.OnAdd
            && operation.TypeMapping?.Converter?.ProviderClrType == typeof(decimal);

    protected override void AppendInsertCommand(
        StringBuilder commandStringBuilder,
        string name,
        string? schema,
        IReadOnlyList<IColumnModification> writeOperations,
        IReadOnlyList<IColumnModification> readOperations)
    {
        if (_mode != KingbaseCompatibilityMode.SqlServer)
        {
            base.AppendInsertCommand(commandStringBuilder, name, schema, writeOperations, readOperations);
            return;
        }

        AppendInsertCommandHeader(commandStringBuilder, name, schema, writeOperations);
        AppendSqlServerOutputClause(commandStringBuilder, readOperations, "INSERTED");
        AppendValuesHeader(commandStringBuilder, writeOperations);
        AppendValues(commandStringBuilder, name, schema, writeOperations);
        commandStringBuilder.AppendLine(SqlGenerationHelper.StatementTerminator);
    }

    protected override void AppendUpdateCommand(
        StringBuilder commandStringBuilder,
        string name,
        string? schema,
        IReadOnlyList<IColumnModification> writeOperations,
        IReadOnlyList<IColumnModification> readOperations,
        IReadOnlyList<IColumnModification> conditionOperations,
        bool appendReturningOneClause = false)
    {
        if (_mode != KingbaseCompatibilityMode.SqlServer)
        {
            base.AppendUpdateCommand(
                commandStringBuilder,
                name,
                schema,
                writeOperations,
                readOperations,
                conditionOperations,
                appendReturningOneClause);
            return;
        }

        AppendUpdateCommandHeader(commandStringBuilder, name, schema, writeOperations);
        AppendSqlServerOutputClause(commandStringBuilder, readOperations, "INSERTED", appendReturningOneClause);
        AppendWhereClause(commandStringBuilder, conditionOperations);
        commandStringBuilder.AppendLine(SqlGenerationHelper.StatementTerminator);
    }

    protected override void AppendDeleteCommand(
        StringBuilder commandStringBuilder,
        string name,
        string? schema,
        IReadOnlyList<IColumnModification> readOperations,
        IReadOnlyList<IColumnModification> conditionOperations,
        bool appendReturningOneClause = false)
    {
        if (_mode != KingbaseCompatibilityMode.SqlServer)
        {
            base.AppendDeleteCommand(
                commandStringBuilder,
                name,
                schema,
                readOperations,
                conditionOperations,
                appendReturningOneClause);
            return;
        }

        AppendDeleteCommandHeader(commandStringBuilder, name, schema);
        AppendSqlServerOutputClause(commandStringBuilder, readOperations, "DELETED", appendReturningOneClause);
        AppendWhereClause(commandStringBuilder, conditionOperations);
        commandStringBuilder.AppendLine(SqlGenerationHelper.StatementTerminator);
    }

    private void AppendSqlServerOutputClause(
        StringBuilder builder,
        IReadOnlyList<IColumnModification> readOperations,
        string source,
        bool appendOne = false)
    {
        if (readOperations.Count == 0 && !appendOne)
        {
            return;
        }

        builder.AppendLine().Append("OUTPUT ");
        var first = true;
        foreach (var operation in readOperations)
        {
            if (!first)
            {
                builder.Append(", ");
            }

            first = false;
            builder.Append(source).Append('.');
            SqlGenerationHelper.DelimitIdentifier(builder, operation.ColumnName);
        }

        if (appendOne)
        {
            if (!first)
            {
                builder.Append(", ");
            }

            builder.Append('1');
        }
    }
}
