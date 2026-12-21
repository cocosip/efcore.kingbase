using System.Globalization;
using System.Text;
using Kingbase.EntityFrameworkCore.Internal;
using Kingbase.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Migrations;

internal sealed class KingbaseMigrationsSqlGenerator : MigrationsSqlGenerator
{
    private readonly KingbaseSchemaGuard _guard;
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseMigrationsSqlGenerator(
        MigrationsSqlGeneratorDependencies dependencies,
        KingbaseSchemaGuard guard,
        KingbaseCompatibilityMode mode)
        : base(dependencies)
    {
        _guard = guard;
        _mode = mode;
    }

    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations,
        IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default)
    {
        var scope = _guard.RequireSchemaForDdl();
        foreach (var operation in operations)
        {
            PrepareOperation(operation, scope);
        }

        return base.Generate(operations, model, options);
    }

    private void PrepareOperation(MigrationOperation operation, string scope)
    {
        switch (operation)
        {
            case SqlOperation:
            case AlterDatabaseOperation:
                return;
            case EnsureSchemaOperation value:
                if (!string.Equals(value.Name, scope, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"The model requests schema '{value.Name}', but provider-managed DDL is scoped to '{scope}'. The provider never creates or touches other schemas.");
                }

                // EF's relational differ emits EnsureSchema for an explicitly configured table
                // schema even when that schema already exists. The provider never creates a
                // schema, so the only safe treatment for the opted-in scope is a no-op.
                return;
            case CreateTableOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case DropTableOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case RenameTableOperation value:
                value.Schema = Scope(value.Schema, scope);
                if (value.NewSchema is not null)
                {
                    value.NewSchema = Scope(value.NewSchema, scope);
                }

                return;
            case AddColumnOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case DropColumnOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case AlterColumnOperation value:
                value.Schema = Scope(value.Schema, scope);
                ValidateAlterColumn(value);
                return;
            case RenameColumnOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case CreateIndexOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case DropIndexOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case RenameIndexOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case AddPrimaryKeyOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case DropPrimaryKeyOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case AddForeignKeyOperation value:
                value.Schema = Scope(value.Schema, scope);
                if (value.PrincipalSchema is not null)
                {
                    value.PrincipalSchema = Scope(value.PrincipalSchema, scope);
                }

                return;
            case DropForeignKeyOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case AddUniqueConstraintOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case DropUniqueConstraintOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case AddCheckConstraintOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case DropCheckConstraintOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case InsertDataOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case UpdateDataOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            case DeleteDataOperation value:
                value.Schema = Scope(value.Schema, scope);
                return;
            default:
                throw new NotSupportedException(
                    $"Migration operation '{operation.GetType().Name}' is not supported by the Kingbase provider in P0. No commands were generated.");
        }
    }

    private static string Scope(string? schema, string scope)
        => schema is null || string.Equals(schema, scope, StringComparison.Ordinal)
            ? scope
            : throw new InvalidOperationException(
                $"The DDL operation targets schema '{schema}', but provider-managed DDL is scoped to '{scope}'.");

    private void ValidateAlterColumn(AlterColumnOperation operation)
    {
        if (IsIdentity(operation.OldColumn) || IsIdentity(operation) || IsComputed(operation.OldColumn) || IsComputed(operation))
        {
            throw new NotSupportedException(
                "AlterColumn for identity or computed columns is not supported in P0. Recreate the column through a reviewed migration instead.");
        }

    }

    private static bool DefaultChanged(AlterColumnOperation operation)
        => !Equals(operation.DefaultValue, operation.OldColumn.DefaultValue)
            || !string.Equals(operation.DefaultValueSql, operation.OldColumn.DefaultValueSql, StringComparison.Ordinal);

    private static bool IsIdentity(ColumnOperation operation)
        => operation.FindAnnotation(KingbaseAnnotationNames.ValueGenerationStrategy)?.Value
            is KingbaseValueGenerationStrategy.IdentityByDefault;

    private static bool IsComputed(ColumnOperation operation)
        => operation.ComputedColumnSql is not null;

    protected override void Generate(
        EnsureSchemaOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        // Scope was validated in Generate(operations, ...); the provider never creates schemas.
    }

    protected override void ColumnDefinition(
        string? schema,
        string table,
        string name,
        ColumnOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (operation.ComputedColumnSql is not null)
        {
            ComputedColumnDefinition(schema, table, name, operation, model, builder);
            return;
        }

        var columnType = operation.ColumnType ?? GetColumnType(schema, table, name, operation, model);
        builder
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(name))
            .Append(" ")
            .Append(columnType);

        if (operation.Collation is not null)
        {
            builder.Append(" COLLATE ").Append(operation.Collation);
        }

        var isIdentity = IsIdentity(operation);
        if (isIdentity && _mode != KingbaseCompatibilityMode.MySql)
        {
            builder.Append(_mode == KingbaseCompatibilityMode.SqlServer
                ? " IDENTITY(1,1)"
                : " GENERATED BY DEFAULT AS IDENTITY");
        }

        builder.Append(operation.IsNullable ? " NULL" : " NOT NULL");
        DefaultValue(operation.DefaultValue, operation.DefaultValueSql, columnType, builder);

        if (isIdentity && _mode == KingbaseCompatibilityMode.MySql)
        {
            builder.Append(" AUTO_INCREMENT");
        }

        if (_mode == KingbaseCompatibilityMode.MySql && operation.Comment is not null)
        {
            builder.Append(" COMMENT ").Append(StringLiteral(operation.Comment));
        }
    }

    protected override void ComputedColumnDefinition(
        string? schema,
        string table,
        string name,
        ColumnOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        var columnType = operation.ColumnType ?? GetColumnType(schema, table, name, operation, model);
        builder
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(name))
            .Append(" ")
            .Append(columnType);

        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            builder.Append(" AS (").Append(operation.ComputedColumnSql!).Append(") PERSISTED");
        }
        else if (_mode == KingbaseCompatibilityMode.Oracle)
        {
            builder.Append(" GENERATED ALWAYS AS (").Append(operation.ComputedColumnSql!).Append(") VIRTUAL");
        }
        else
        {
            builder.Append(" GENERATED ALWAYS AS (").Append(operation.ComputedColumnSql!).Append(") STORED");
        }

        if (operation.IsNullable)
        {
            builder.Append(" NULL");
        }
    }

    protected override void Generate(
        CreateTableOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        base.Generate(operation, model, builder, terminate);
        if (!terminate)
        {
            return;
        }

        AppendTableComment(operation.Schema, operation.Name, operation.Comment, builder);
        foreach (var column in operation.Columns)
        {
            AppendColumnComment(operation.Schema, operation.Name, column.Name, column.Comment, _mode == KingbaseCompatibilityMode.MySql, builder);
        }
    }

    protected override void Generate(
        AddColumnOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        base.Generate(operation, model, builder, terminate);
        if (terminate)
        {
            AppendColumnComment(operation.Schema, operation.Table, operation.Name, operation.Comment, _mode == KingbaseCompatibilityMode.MySql, builder);
        }
    }

    protected override void Generate(
        DropIndexOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        builder.Append("DROP INDEX ");
        if (_mode is KingbaseCompatibilityMode.MySql or KingbaseCompatibilityMode.SqlServer)
        {
            builder.Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name))
                .Append(" ON ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table!, operation.Schema));
        }
        else
        {
            builder.Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name, operation.Schema));
        }

        builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        if (terminate)
        {
            EndStatement(builder);
        }
    }

    protected override void Generate(
        RenameColumnOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            builder.Append("EXEC sp_rename ")
                .Append(StringLiteral(TableObjectName(operation.Schema, operation.Table, operation.Name)))
                .Append(", ")
                .Append(StringLiteral(operation.NewName))
                .Append(", N'COLUMN'");
        }
        else
        {
            builder.Append("ALTER TABLE ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table, operation.Schema))
                .Append(" RENAME COLUMN ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name))
                .Append(" TO ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.NewName));
        }

        builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        EndStatement(builder);
    }

    protected override void Generate(
        RenameTableOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            builder.Append("EXEC sp_rename ")
                .Append(StringLiteral(TableObjectName(operation.Schema, operation.Name)))
                .Append(", ")
                .Append(StringLiteral(operation.NewName!));
        }
        else
        {
            builder.Append("ALTER TABLE ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name, operation.Schema))
                .Append(" RENAME TO ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.NewName!));
        }

        builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        EndStatement(builder);
    }

    protected override void Generate(
        RenameIndexOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (_mode == KingbaseCompatibilityMode.MySql)
        {
            builder.Append("ALTER TABLE ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table!, operation.Schema))
                .Append(" RENAME INDEX ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name))
                .Append(" TO ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.NewName!));
        }
        else if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            builder.Append("EXEC sp_rename ")
                .Append(StringLiteral(TableObjectName(operation.Schema, operation.Table!, operation.Name)))
                .Append(", ")
                .Append(StringLiteral(operation.NewName!))
                .Append(", N'INDEX'");
        }
        else
        {
            builder.Append("ALTER INDEX ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name, operation.Schema))
                .Append(" RENAME TO ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.NewName));
        }

        builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        EndStatement(builder);
    }

    protected override void Generate(
        AlterColumnOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        var columnType = operation.ColumnType ?? GetColumnType(operation.Schema, operation.Table, operation.Name, operation, model);
        if (_mode is KingbaseCompatibilityMode.MySql or KingbaseCompatibilityMode.Oracle)
        {
            builder.Append("ALTER TABLE ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table, operation.Schema))
                .Append(_mode == KingbaseCompatibilityMode.MySql ? " MODIFY COLUMN " : " MODIFY (");
            ColumnDefinition(operation.Schema, operation.Table, operation.Name, operation, model, builder);
            builder.AppendLine(_mode == KingbaseCompatibilityMode.MySql ? ";" : ");");
            EndStatement(builder);
            AppendColumnComment(operation.Schema, operation.Table, operation.Name, operation.Comment, _mode == KingbaseCompatibilityMode.MySql, builder);
            return;
        }

        var table = Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table, operation.Schema);
        var column = Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name);
        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            builder.Append("ALTER TABLE ").Append(table)
                .Append(" ALTER COLUMN ").Append(column)
                .Append(" ").Append(columnType)
                .Append(operation.IsNullable ? " NULL" : " NOT NULL")
                .AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
            EndStatement(builder);
            if (DefaultChanged(operation))
            {
                AppendSqlServerDefaultChange(operation, table, column, columnType, builder);
            }
            AppendColumnComment(operation.Schema, operation.Table, operation.Name, operation.Comment, false, builder);
            return;
        }

        builder.Append("ALTER TABLE ").Append(table)
            .Append(" ALTER COLUMN ").Append(column)
            .Append(" TYPE ").Append(columnType);
        if (!operation.IsNullable && operation.OldColumn.IsNullable)
        {
            builder.AppendLine(";").Append("ALTER TABLE ").Append(table)
                .Append(" ALTER COLUMN ").Append(column).Append(" SET NOT NULL");
        }
        else if (operation.IsNullable && !operation.OldColumn.IsNullable)
        {
            builder.AppendLine(";").Append("ALTER TABLE ").Append(table)
                .Append(" ALTER COLUMN ").Append(column).Append(" DROP NOT NULL");
        }

        if (DefaultChanged(operation))
        {
            builder.AppendLine(";").Append("ALTER TABLE ").Append(table)
                .Append(" ALTER COLUMN ").Append(column).Append(" ");
            if (operation.DefaultValue is null && operation.DefaultValueSql is null)
            {
                builder.Append("DROP DEFAULT");
            }
            else
            {
                builder.Append("SET");
                DefaultValue(operation.DefaultValue, operation.DefaultValueSql, columnType, builder);
            }
        }

        builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        EndStatement(builder);
        AppendColumnComment(operation.Schema, operation.Table, operation.Name, operation.Comment, false, builder);
    }

    private void AppendTableComment(
        string? schema,
        string table,
        string? comment,
        MigrationCommandListBuilder builder)
    {
        if (comment is null)
        {
            return;
        }

        if (_mode == KingbaseCompatibilityMode.MySql)
        {
            builder.Append("ALTER TABLE ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(table, schema))
                .Append(" COMMENT = ")
                .Append(StringLiteral(comment))
                .AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        }
        else
        {
            builder.Append("COMMENT ON TABLE ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(table, schema))
                .Append(" IS ")
                .Append(StringLiteral(comment))
                .AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        }

        EndStatement(builder);
    }

    private void AppendColumnComment(
        string? schema,
        string table,
        string name,
        string? comment,
        bool alreadyInline,
        MigrationCommandListBuilder builder)
    {
        if (comment is null || alreadyInline)
        {
            return;
        }

        builder.Append("COMMENT ON COLUMN ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(table, schema))
            .Append(".")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(name))
            .Append(" IS ")
            .Append(StringLiteral(comment))
            .AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        EndStatement(builder);
    }

    private void AppendSqlServerDefaultChange(
        AlterColumnOperation operation,
        string table,
        string column,
        string columnType,
        MigrationCommandListBuilder builder)
    {
        var schema = operation.Schema ?? string.Empty;
        var escapedTable = table.Replace("'", "''", StringComparison.Ordinal);
        builder.AppendLine("DECLARE @ef_default sysname;")
            .Append("SELECT @ef_default = dc.name FROM sys.default_constraints AS dc ")
            .Append("JOIN sys.columns AS c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id ")
            .Append("JOIN sys.tables AS t ON t.object_id = c.object_id ")
            .Append("JOIN sys.schemas AS s ON s.schema_id = t.schema_id ")
            .Append("WHERE s.name = ").Append(StringLiteral(schema))
            .Append(" AND t.name = ").Append(StringLiteral(operation.Table))
            .Append(" AND c.name = ").Append(StringLiteral(operation.Name)).AppendLine(";")
            .Append("IF @ef_default IS NOT NULL EXEC(N'ALTER TABLE ").Append(escapedTable)
            .Append(" DROP CONSTRAINT [' + REPLACE(@ef_default, N']', N']]') + N']');")
            .AppendLine();
        if (operation.DefaultValue is not null || operation.DefaultValueSql is not null)
        {
            builder.Append("ALTER TABLE ").Append(table).Append(" ADD");
            DefaultValue(operation.DefaultValue, operation.DefaultValueSql, columnType, builder);
            builder.Append(" FOR ").Append(column).AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        }

        EndStatement(builder);
    }

    private string StringLiteral(string value)
        => Dependencies.TypeMappingSource.FindMapping(typeof(string))!.GenerateSqlLiteral(value);

    private string TableObjectName(string? schema, string table, string? extra = null)
        => string.IsNullOrEmpty(extra)
            ? string.IsNullOrEmpty(schema) ? table : $"{schema}.{table}"
            : string.IsNullOrEmpty(schema) ? $"{table}.{extra}" : $"{schema}.{table}.{extra}";
}
