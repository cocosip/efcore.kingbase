using System.Globalization;
using System.Text;
using Kingbase.EntityFrameworkCore.Internal;
using Kingbase.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.Migrations;

internal sealed class KingbaseMigrationsSqlGenerator : MigrationsSqlGenerator
{
    private readonly KingbaseSchemaGuard _guard;
    private readonly KingbaseCompatibilityMode _mode;
    private readonly Dictionary<MigrationOperation, string?> _originalSchemas = [];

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
        _originalSchemas.Clear();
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
            case AlterTableOperation value:
                value.Schema = Scope(value.Schema, scope);
                if (value.OldTable is not null)
                {
                    value.OldTable.Schema = Scope(value.OldTable.Schema, scope);
                }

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
                if (value.OnDelete == ReferentialAction.SetDefault
                    || value.OnUpdate == ReferentialAction.SetDefault)
                {
                    throw new NotSupportedException(
                        "Foreign key SET DEFAULT actions are not supported by the Kingbase provider in P0.");
                }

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
                _originalSchemas[value] = value.Schema;
                value.Schema = Scope(value.Schema, scope);
                return;
            case UpdateDataOperation value:
                _originalSchemas[value] = value.Schema;
                value.Schema = Scope(value.Schema, scope);
                return;
            case DeleteDataOperation value:
                _originalSchemas[value] = value.Schema;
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

    protected override IEnumerable<IReadOnlyModificationCommand> GenerateModificationCommands(
        InsertDataOperation operation,
        IModel? model)
    {
        var originalSchema = OriginalSchema(operation);
        for (var row = 0; row < operation.Values.GetLength(0); row++)
        {
            var command = CreateCommand(operation.Table, operation.Schema);
            command.EntityState = EntityState.Added;

            for (var columnIndex = 0; columnIndex < operation.Columns.Length; columnIndex++)
            {
                var value = operation.Values[row, columnIndex];
                var columnType = ColumnType(operation.ColumnTypes, columnIndex);
                var columnMapping = ResolveColumn(
                    model,
                    operation.Table,
                    originalSchema,
                    operation.Columns[columnIndex],
                    columnType);
                var typeMapping = ResolveTypeMapping(columnMapping, value, columnType);

                command.AddColumnModification(
                    new ColumnModificationParameters(
                        operation.Columns[columnIndex],
                        originalValue: null,
                        value,
                        columnMapping?.Property,
                        columnType,
                        typeMapping,
                        read: false,
                        write: true,
                        key: true,
                        condition: false,
                        Dependencies.LoggingOptions.IsSensitiveDataLoggingEnabled,
                        columnMapping?.Column.IsNullable));
            }

            yield return command;
        }
    }

    protected override IEnumerable<IReadOnlyModificationCommand> GenerateModificationCommands(
        DeleteDataOperation operation,
        IModel? model)
    {
        var originalSchema = OriginalSchema(operation);
        for (var row = 0; row < operation.KeyValues.GetLength(0); row++)
        {
            var command = CreateCommand(operation.Table, operation.Schema);
            command.EntityState = EntityState.Deleted;

            for (var columnIndex = 0; columnIndex < operation.KeyColumns.Length; columnIndex++)
            {
                var value = operation.KeyValues[row, columnIndex];
                var columnType = ColumnType(operation.KeyColumnTypes, columnIndex);
                var columnMapping = ResolveColumn(
                    model,
                    operation.Table,
                    originalSchema,
                    operation.KeyColumns[columnIndex],
                    columnType);
                var typeMapping = ResolveTypeMapping(columnMapping, value, columnType);

                command.AddColumnModification(
                    new ColumnModificationParameters(
                        operation.KeyColumns[columnIndex],
                        originalValue: null,
                        value,
                        columnMapping?.Property,
                        columnType,
                        typeMapping,
                        read: false,
                        write: true,
                        key: true,
                        condition: true,
                        Dependencies.LoggingOptions.IsSensitiveDataLoggingEnabled,
                        columnMapping?.Column.IsNullable));
            }

            yield return command;
        }
    }

    protected override IEnumerable<IReadOnlyModificationCommand> GenerateModificationCommands(
        UpdateDataOperation operation,
        IModel? model)
    {
        var originalSchema = OriginalSchema(operation);
        for (var row = 0; row < operation.KeyValues.GetLength(0); row++)
        {
            var command = CreateCommand(operation.Table, operation.Schema);
            command.EntityState = EntityState.Modified;

            for (var keyIndex = 0; keyIndex < operation.KeyColumns.Length; keyIndex++)
            {
                var value = operation.KeyValues[row, keyIndex];
                var columnType = ColumnType(operation.KeyColumnTypes, keyIndex);
                var columnMapping = ResolveColumn(
                    model,
                    operation.Table,
                    originalSchema,
                    operation.KeyColumns[keyIndex],
                    columnType);
                var typeMapping = ResolveTypeMapping(columnMapping, value, columnType);

                command.AddColumnModification(
                    new ColumnModificationParameters(
                        operation.KeyColumns[keyIndex],
                        originalValue: null,
                        value,
                        columnMapping?.Property,
                        columnType,
                        typeMapping,
                        read: false,
                        write: false,
                        key: true,
                        condition: true,
                        Dependencies.LoggingOptions.IsSensitiveDataLoggingEnabled,
                        columnMapping?.Column.IsNullable));
            }

            for (var columnIndex = 0; columnIndex < operation.Columns.Length; columnIndex++)
            {
                var value = operation.Values[row, columnIndex];
                var columnType = ColumnType(operation.ColumnTypes, columnIndex);
                var columnMapping = ResolveColumn(
                    model,
                    operation.Table,
                    originalSchema,
                    operation.Columns[columnIndex],
                    columnType);
                var typeMapping = ResolveTypeMapping(columnMapping, value, columnType);

                command.AddColumnModification(
                    new ColumnModificationParameters(
                        operation.Columns[columnIndex],
                        originalValue: null,
                        value,
                        columnMapping?.Property,
                        columnType,
                        typeMapping,
                        read: false,
                        write: true,
                        key: false,
                        condition: false,
                        Dependencies.LoggingOptions.IsSensitiveDataLoggingEnabled,
                        columnMapping?.Column.IsNullable));
            }

            yield return command;
        }
    }

    private INonTrackedModificationCommand CreateCommand(string table, string? schema)
        => Dependencies.ModificationCommandFactory.CreateNonTrackedModificationCommand(
            new NonTrackedModificationCommandParameters(
                table,
                schema,
                Dependencies.LoggingOptions.IsSensitiveDataLoggingEnabled));

    private RelationalTypeMapping? ResolveTypeMapping(
        IColumnMapping? columnMapping,
        object? value,
        string? columnType)
        => columnMapping?.TypeMapping
            ?? (value is null
                ? columnType is null ? null : Dependencies.TypeMappingSource.FindMapping(columnType)
                : Dependencies.TypeMappingSource.FindMapping(value.GetType(), columnType));

    private string? OriginalSchema(MigrationOperation operation)
        => _originalSchemas.TryGetValue(operation, out var schema)
            ? schema
            : operation is TableOperation table ? table.Schema : null;

    private static string? ColumnType(string[]? columnTypes, int index)
        => columnTypes is null ? null : columnTypes[index];

    private static IColumnMapping? ResolveColumn(
        IModel? model,
        string tableName,
        string? schema,
        string columnName,
        string? columnType)
    {
        if (columnType is not null)
        {
            return null;
        }

        if (model is null)
        {
            throw new InvalidOperationException(
                $"There is no model available to resolve column '{columnName}' in table '{tableName}'.");
        }

        var table = model.GetRelationalModel().FindTable(tableName, schema ?? model.GetDefaultSchema());
        if (table is null)
        {
            throw new InvalidOperationException(
                $"There is no entity type mapped to table '{tableName}' which is used in a data operation.");
        }

        var column = table.FindColumn(columnName);
        if (column is null)
        {
            throw new InvalidOperationException(
                $"There is no property mapped to column '{columnName}' in table '{tableName}' which is used in a data operation.");
        }

        return column.PropertyMappings.First();
    }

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
        if (_mode == KingbaseCompatibilityMode.Oracle && IsIdentity(operation))
        {
            var identityClrType = Nullable.GetUnderlyingType(operation.ClrType) ?? operation.ClrType;
            columnType = identityClrType switch
            {
                var type when type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) => "smallint",
                var type when type == typeof(ushort) || type == typeof(int) => "integer",
                var type when type == typeof(uint) || type == typeof(long) => "bigint",
                _ => columnType switch
                {
                    "number(5,0)" => "smallint",
                    "number(10,0)" => "integer",
                    "number(19,0)" => "bigint",
                    _ => columnType
                }
            };
        }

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
        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            throw new NotSupportedException(
                "Computed columns are not supported in KingbaseES V9R1C10 SqlServer compatibility mode: the server rejects both T-SQL AS/PERSISTED and GENERATED ALWAYS syntax.");
        }

        var columnType = operation.ColumnType ?? GetColumnType(schema, table, name, operation, model);
        builder
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(name))
            .Append(" ")
            .Append(columnType);

        builder.Append(" GENERATED ALWAYS AS (").Append(operation.ComputedColumnSql!).Append(") STORED");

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
        AlterTableOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (operation.Comment is not null)
        {
            AppendTableComment(operation.Schema, operation.Name, operation.Comment, builder);
            return;
        }

        if (operation.OldTable?.Comment is not null)
        {
            AppendRemoveTableComment(operation.Schema, operation.Name, builder);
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
        DropPrimaryKeyOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        if (_mode != KingbaseCompatibilityMode.MySql)
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        builder.Append("ALTER TABLE ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table, operation.Schema))
            .Append(" DROP PRIMARY KEY");
        if (terminate)
        {
            builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
            EndStatement(builder);
        }
    }

    protected override void Generate(
        DropForeignKeyOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        if (_mode != KingbaseCompatibilityMode.MySql)
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        builder.Append("ALTER TABLE ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table, operation.Schema))
            .Append(" DROP FOREIGN KEY ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name));
        if (terminate)
        {
            builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
            EndStatement(builder);
        }
    }

    protected override void Generate(
        DropUniqueConstraintOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (_mode != KingbaseCompatibilityMode.MySql)
        {
            base.Generate(operation, model, builder);
            return;
        }

        builder.Append("ALTER TABLE ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table, operation.Schema))
            .Append(" DROP INDEX ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name))
            .AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        EndStatement(builder);
    }

    protected override void Generate(
        DropCheckConstraintOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (_mode != KingbaseCompatibilityMode.MySql)
        {
            base.Generate(operation, model, builder);
            return;
        }

        builder.Append("ALTER TABLE ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table, operation.Schema))
            .Append(" DROP CHECK ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Name))
            .AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        EndStatement(builder);
    }

    protected override void Generate(
        DropColumnOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        if (_mode != KingbaseCompatibilityMode.SqlServer)
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        var table = Dependencies.SqlGenerationHelper.DelimitIdentifier(operation.Table, operation.Schema);
        AppendSqlServerDefaultLookup(operation.Schema ?? string.Empty, operation.Table, operation.Name, builder);
        AppendSqlServerDropDefaultConstraint(table.Replace("'", "''", StringComparison.Ordinal), builder);
        EndStatement(builder);
        base.Generate(operation, model, builder, terminate);
    }

    protected override void Generate(
        RenameColumnOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            builder.Append("EXEC sp_rename ")
                .Append(NStringLiteral(TableObjectName(operation.Schema, operation.Table, operation.Name)))
                .Append(", ")
                .Append(NStringLiteral(operation.NewName))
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
                .Append(NStringLiteral(TableObjectName(operation.Schema, operation.Name)))
                .Append(", ")
                .Append(NStringLiteral(operation.NewName!));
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
                .Append(NStringLiteral(TableObjectName(operation.Schema, operation.Table!, operation.Name)))
                .Append(", ")
                .Append(NStringLiteral(operation.NewName!))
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
            AppendColumnComment(
                operation.Schema,
                operation.Table,
                operation.Name,
                operation.Comment,
                _mode == KingbaseCompatibilityMode.MySql,
                builder,
                clearIfNull: operation.Comment is null && operation.OldColumn.Comment is not null);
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
            AppendColumnComment(
                operation.Schema,
                operation.Table,
                operation.Name,
                operation.Comment,
                false,
                builder,
                clearIfNull: operation.Comment is null && operation.OldColumn.Comment is not null);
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
        AppendColumnComment(
            operation.Schema,
            operation.Table,
            operation.Name,
            operation.Comment,
            false,
            builder,
            clearIfNull: operation.Comment is null && operation.OldColumn.Comment is not null);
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
        else if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            AppendSqlServerComment(schema, table, column: null, comment, builder);
            return;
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

    private void AppendRemoveTableComment(
        string? schema,
        string table,
        MigrationCommandListBuilder builder)
    {
        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            AppendSqlServerDropComment(schema, table, name: null, builder);
            return;
        }

        if (_mode == KingbaseCompatibilityMode.MySql)
        {
            builder.Append("ALTER TABLE ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(table, schema))
                .Append(" COMMENT = ''")
                .AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        }
        else
        {
            builder.Append("COMMENT ON TABLE ")
                .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(table, schema))
                .Append(" IS ")
                .Append(_mode == KingbaseCompatibilityMode.Oracle ? StringLiteral("") : "NULL")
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
        MigrationCommandListBuilder builder,
        bool clearIfNull = false)
    {
        if (alreadyInline)
        {
            return;
        }

        if (comment is null)
        {
            if (!clearIfNull)
            {
                return;
            }

            AppendRemoveColumnComment(schema, table, name, builder);
            return;
        }

        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            AppendSqlServerComment(schema, table, name, comment, builder);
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

    private void AppendRemoveColumnComment(
        string? schema,
        string table,
        string name,
        MigrationCommandListBuilder builder)
    {
        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            AppendSqlServerDropComment(schema, table, name, builder);
            return;
        }

        builder.Append("COMMENT ON COLUMN ")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(table, schema))
            .Append(".")
            .Append(Dependencies.SqlGenerationHelper.DelimitIdentifier(name))
            .Append(" IS ")
            .Append(_mode == KingbaseCompatibilityMode.Oracle ? StringLiteral("") : "NULL")
            .AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        EndStatement(builder);
    }

    private void AppendSqlServerDropComment(
        string? schema,
        string table,
        string? name,
        MigrationCommandListBuilder builder)
    {
        var schemaLiteral = NStringLiteral(schema ?? string.Empty);
        var tableLiteral = NStringLiteral(table);
        var levelKey = "N'SCHEMA', " + schemaLiteral
            + ", N'TABLE', " + tableLiteral;
        var levels = "@level0type = N'SCHEMA', @level0name = " + schemaLiteral
            + ", @level1type = N'TABLE', @level1name = " + tableLiteral;
        if (name is not null)
        {
            var columnLiteral = NStringLiteral(name);
            levelKey += ", N'COLUMN', " + columnLiteral;
            levels += ", @level2type = N'COLUMN', @level2name = " + columnLiteral;
        }

        builder.AppendLine(
                "IF EXISTS (SELECT 1 FROM sys.fn_listextendedproperty(N'MS_Description', "
                + levelKey
                + "))")
            .Append("    EXEC sys.sp_dropextendedproperty @name = N'MS_Description', ")
            .Append(levels)
            .AppendLine(";");
        EndStatement(builder);
    }

    private void AppendSqlServerComment(
        string? schema,
        string table,
        string? column,
        string comment,
        MigrationCommandListBuilder builder)
    {
        var schemaName = schema ?? string.Empty;
        var schemaLiteral = NStringLiteral(schemaName);
        var tableLiteral = NStringLiteral(table);
        var valueLiteral = NStringLiteral(comment);
        var level0 = "@level0type = N'SCHEMA', @level0name = " + schemaLiteral;
        var level1 = "@level1type = N'TABLE', @level1name = " + tableLiteral;
        var levels = level0 + ", " + level1;
        var levelKey = "N'SCHEMA', " + schemaLiteral + ", N'TABLE', " + tableLiteral;
        if (column is not null)
        {
            var columnLiteral = NStringLiteral(column);
            levels += ", @level2type = N'COLUMN', @level2name = " + columnLiteral;
            levelKey += ", N'COLUMN', " + columnLiteral;
        }

        builder.AppendLine(
                "IF EXISTS (SELECT 1 FROM sys.fn_listextendedproperty(N'MS_Description', "
                + levelKey
                + "))")
            .AppendLine(
                "    EXEC sys.sp_updateextendedproperty @name = N'MS_Description', @value = "
                + valueLiteral
                + ", "
                + levels
                + ";")
            .AppendLine("ELSE")
            .Append(
                "    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = "
                + valueLiteral
                + ", "
                + levels
                + ";")
            .AppendLine();
        EndStatement(builder);
    }

    private string NStringLiteral(string value)
        => _mode == KingbaseCompatibilityMode.SqlServer ? "N" + StringLiteral(value) : StringLiteral(value);

    private void AppendSqlServerDefaultChange(
        AlterColumnOperation operation,
        string table,
        string column,
        string columnType,
        MigrationCommandListBuilder builder)
    {
        var schema = operation.Schema ?? string.Empty;
        var escapedTable = table.Replace("'", "''", StringComparison.Ordinal);
        AppendSqlServerDefaultLookup(schema, operation.Table, operation.Name, builder);
        AppendSqlServerDropDefaultConstraint(escapedTable, builder);
        if (operation.DefaultValue is not null || operation.DefaultValueSql is not null)
        {
            builder.Append("ALTER TABLE ").Append(table).Append(" ADD");
            DefaultValue(operation.DefaultValue, operation.DefaultValueSql, columnType, builder);
            builder.Append(" FOR ").Append(column).AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
        }

        EndStatement(builder);
    }

    private void AppendSqlServerDefaultLookup(
        string schema,
        string table,
        string column,
        MigrationCommandListBuilder builder)
    {
        builder.AppendLine("DECLARE @ef_default sysname;")
            .Append("SELECT @ef_default = dc.name FROM sys.default_constraints AS dc ")
            .Append("JOIN sys.columns AS c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id ")
            .Append("JOIN sys.tables AS t ON t.object_id = c.object_id ")
            .Append("JOIN sys.schemas AS s ON s.schema_id = t.schema_id ")
            .Append("WHERE s.name = ").Append(NStringLiteral(schema))
            .Append(" AND t.name = ").Append(NStringLiteral(table))
            .Append(" AND c.name = ").Append(NStringLiteral(column)).AppendLine(";");
    }

    private static void AppendSqlServerDropDefaultConstraint(
        string escapedTable,
        MigrationCommandListBuilder builder)
    {
        builder.Append("IF @ef_default IS NOT NULL EXEC(N'ALTER TABLE ").Append(escapedTable)
            .Append(" DROP CONSTRAINT [' + REPLACE(@ef_default, N']', N']]') + N']');")
            .AppendLine();
    }

    private string StringLiteral(string value)
        => Dependencies.TypeMappingSource.FindMapping(typeof(string))!.GenerateSqlLiteral(value);

    private string TableObjectName(string? schema, string table, string? extra = null)
        => string.IsNullOrEmpty(extra)
            ? string.IsNullOrEmpty(schema) ? table : $"{schema}.{table}"
            : string.IsNullOrEmpty(schema) ? $"{table}.{extra}" : $"{schema}.{table}.{extra}";
}
