using System.Globalization;
using Kingbase.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Migrations;

internal sealed class KingbaseHistoryRepository : HistoryRepository
{
    private const long MigrationLockKey = 0x4B494E4742415345L;

    private readonly KingbaseSchemaGuard _guard;
    private readonly KingbaseCompatibilityMode _mode;
    private readonly string? _schema;
    private readonly IRelationalTypeMappingSource _typeMappingSource;

    public KingbaseHistoryRepository(
        HistoryRepositoryDependencies dependencies,
        KingbaseSchemaGuard guard,
        KingbaseCompatibilityMode mode,
        string? schema,
        IRelationalTypeMappingSource typeMappingSource)
        : base(dependencies)
    {
        _guard = guard;
        _mode = mode;
        _schema = schema;
        _typeMappingSource = typeMappingSource;
    }

    public override LockReleaseBehavior LockReleaseBehavior => LockReleaseBehavior.Connection;

    protected override string? TableSchema
    {
        get
        {
            var configured = base.TableSchema;
            return configured is null ? _schema : _guard.ResolveSchema(configured);
        }
    }

    protected override string ExistsSql
    {
        get
        {
            var schemaExpression = TableSchema is { } schema
                ? StringLiteral(schema)
                : "(" + KingbaseSchemaGuard.CurrentSchemaSql(_mode) + ")";
            return "SELECT COUNT(*) FROM pg_catalog.pg_class c "
                + "JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = "
                + schemaExpression
                + " AND c.relname = "
                + StringLiteral(TableName)
                + " AND c.relkind IN ('r', 'p')";
        }
    }

    protected override bool InterpretExistsResult(object? value)
        => value is not null and not DBNull
            && Convert.ToInt64(value, CultureInfo.InvariantCulture) > 0;

    public override string GetCreateIfNotExistsScript()
    {
        var script = GetCreateScript();
        if (_mode is KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.MySql)
        {
            const string prefix = "CREATE TABLE ";
            var index = script.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (index >= 0)
            {
                return script.Insert(index + prefix.Length, "IF NOT EXISTS ");
            }
        }

        if (_mode == KingbaseCompatibilityMode.SqlServer)
        {
            var table = SqlGenerationHelper.DelimitIdentifier(TableName, TableSchema);
            return "IF OBJECT_ID(N'" + table.Replace("'", "''", StringComparison.Ordinal)
                + "', N'U') IS NULL\nBEGIN\n" + script + "\nEND;\n";
        }

        if (_mode == KingbaseCompatibilityMode.Oracle)
        {
            var escaped = script.Replace("'", "''", StringComparison.Ordinal);
            return "BEGIN\n    EXECUTE IMMEDIATE '" + escaped
                + "';\nEXCEPTION\n    WHEN OTHERS THEN\n        IF SQLCODE != -955 THEN\n            RAISE;\n        END IF;\nEND;\n/\n";
        }

        return script;
    }

    public override string GetCreateScript()
    {
        _guard.RequireSchemaForDdl();
        return base.GetCreateScript();
    }

    public override IMigrationsDatabaseLock AcquireDatabaseLock()
    {
        PrepareLock();
        var acquireCommand = BuildLockCommand("SELECT pg_advisory_lock({0})");
        var parameters = CreateLockParameters(acquireCommand.ParameterValues);
        acquireCommand.RelationalCommand.ExecuteScalar(parameters);
        return new KingbaseMigrationDatabaseLock(
            BuildLockCommand("SELECT pg_advisory_unlock({0})").RelationalCommand,
            parameters,
            this);
    }

    public override async Task<IMigrationsDatabaseLock> AcquireDatabaseLockAsync(
        CancellationToken cancellationToken = default)
    {
        await PrepareLockAsync(cancellationToken).ConfigureAwait(false);
        var acquireCommand = BuildLockCommand("SELECT pg_advisory_lock({0})");
        var parameters = CreateLockParameters(acquireCommand.ParameterValues);
        await acquireCommand.RelationalCommand
            .ExecuteScalarAsync(parameters, cancellationToken)
            .ConfigureAwait(false);
        return new KingbaseMigrationDatabaseLock(
            BuildLockCommand("SELECT pg_advisory_unlock({0})").RelationalCommand,
            parameters,
            this);
    }

    public override string GetBeginIfNotExistsScript(string migrationId)
        => BeginIdempotentScript(migrationId, exists: false);

    public override string GetBeginIfExistsScript(string migrationId)
        => BeginIdempotentScript(migrationId, exists: true);

    public override string GetEndIfScript()
        => _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => "    END IF;\nEND\n$EF$;\n",
            KingbaseCompatibilityMode.Oracle => "]';\n    END IF;\nEND;\n/\n",
            KingbaseCompatibilityMode.SqlServer => "END;\n",
            KingbaseCompatibilityMode.MySql =>
                "    END IF;\nEND$$\nDELIMITER ;\nCALL __ef_kingbase_idempotent();\nDROP PROCEDURE __ef_kingbase_idempotent;\n",
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
        };

    private void PrepareLock()
    {
        _guard.RequireSchemaForDdl();
        _ = TableSchema;
        _guard.ValidateCurrentSchema();
    }

    private async Task PrepareLockAsync(CancellationToken cancellationToken)
    {
        _guard.RequireSchemaForDdl();
        _ = TableSchema;
        await _guard.ValidateCurrentSchemaAsync(cancellationToken).ConfigureAwait(false);
    }

    private RelationalCommandParameterObject CreateLockParameters(IReadOnlyDictionary<string, object?> parameterValues)
        => new(
            Dependencies.Connection,
            parameterValues,
            null,
            Dependencies.CurrentContext.Context,
            Dependencies.CommandLogger,
            CommandSource.Migrations);

    private RawSqlCommand BuildLockCommand(string sql)
        => Dependencies.RawSqlCommandBuilder.Build(sql, new object?[] { MigrationLockKey });

    private string StringLiteral(string value)
        => _typeMappingSource.FindMapping(typeof(string))!.GenerateSqlLiteral(value);

    private string BeginIdempotentScript(string migrationId, bool exists)
    {
        var table = SqlGenerationHelper.DelimitIdentifier(TableName, TableSchema);
        var migrationColumn = SqlGenerationHelper.DelimitIdentifier(MigrationIdColumnName);
        var id = StringLiteral(migrationId);
        var condition = $"{(exists ? string.Empty : "NOT ")}EXISTS (SELECT 1 FROM {table} WHERE {migrationColumn} = {id})";

        return _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql =>
                "DO $EF$\nBEGIN\n    IF " + condition + " THEN\n",
            KingbaseCompatibilityMode.Oracle =>
                "DECLARE\n    v_count NUMBER;\nBEGIN\n"
                + $"    SELECT COUNT(*) INTO v_count FROM {table} WHERE {migrationColumn} = {id};\n"
                + "    IF v_count " + (exists ? "> 0" : "= 0") + " THEN\n"
                + "        EXECUTE IMMEDIATE q'[\n",
            KingbaseCompatibilityMode.SqlServer =>
                "IF " + condition + "\nBEGIN\n",
            KingbaseCompatibilityMode.MySql =>
                "DROP PROCEDURE IF EXISTS __ef_kingbase_idempotent;\nDELIMITER $$\n"
                + "CREATE PROCEDURE __ef_kingbase_idempotent()\nBEGIN\n"
                + "    IF " + condition + " THEN\n",
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
        };
    }
}
