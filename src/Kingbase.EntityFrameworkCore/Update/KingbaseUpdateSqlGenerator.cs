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
