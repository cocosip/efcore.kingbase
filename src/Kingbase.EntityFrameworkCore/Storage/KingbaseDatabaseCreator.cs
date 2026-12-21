using System.Data;
using System.Data.Common;
using System.Globalization;
using KingbaseConnector;
using Kingbase.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

internal sealed class KingbaseDatabaseCreator : RelationalDatabaseCreator
{
    private readonly KingbaseSchemaGuard _guard;
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseDatabaseCreator(
        RelationalDatabaseCreatorDependencies dependencies,
        KingbaseSchemaGuard guard,
        KingbaseCompatibilityMode mode)
        : base(dependencies)
    {
        _guard = guard;
        _mode = mode;
    }

    public override bool Exists()
    {
        var opened = false;
        try
        {
            opened = Dependencies.Connection.Open();
            return true;
        }
        catch (KingbaseException exception) when (exception.SqlState == "3D000")
        {
            return false;
        }
        finally
        {
            if (opened)
            {
                Dependencies.Connection.Close();
            }
        }
    }

    public override async Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
    {
        var opened = false;
        try
        {
            opened = await Dependencies.Connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (KingbaseException exception) when (exception.SqlState == "3D000")
        {
            return false;
        }
        finally
        {
            if (opened)
            {
                Dependencies.Connection.Close();
            }
        }
    }

    public override bool HasTables()
    {
        var opened = false;
        try
        {
            opened = Dependencies.Connection.Open();
            var schema = _guard.Schema ?? ReadCurrentSchema();
            return SchemaHasTables(schema);
        }
        finally
        {
            if (opened)
            {
                Dependencies.Connection.Close();
            }
        }
    }

    public override async Task<bool> HasTablesAsync(CancellationToken cancellationToken = default)
    {
        var opened = false;
        try
        {
            opened = await Dependencies.Connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var schema = _guard.Schema ?? await ReadCurrentSchemaAsync(cancellationToken).ConfigureAwait(false);
            return await SchemaHasTablesAsync(schema, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (opened)
            {
                Dependencies.Connection.Close();
            }
        }
    }

    public override void Create()
        => throw new NotSupportedException("The Kingbase provider never creates a database. Provision the database first.");

    public override Task CreateAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The Kingbase provider never creates a database. Provision the database first.");

    public override void Delete()
        => throw new NotSupportedException("The Kingbase provider never drops a database. The provider never deletes databases or schemas.");

    public override Task DeleteAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The Kingbase provider never drops a database. The provider never deletes databases or schemas.");

    public override bool EnsureDeleted()
        => throw new NotSupportedException("The Kingbase provider never drops a database. EnsureDeleted is not supported because it could delete data outside the opted-in schema.");

    public override Task<bool> EnsureDeletedAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The Kingbase provider never drops a database. EnsureDeleted is not supported because it could delete data outside the opted-in schema.");

    public override bool EnsureCreated()
    {
        _guard.RequireSchemaForDdl();
        return base.EnsureCreated();
    }

    public override Task<bool> EnsureCreatedAsync(CancellationToken cancellationToken = default)
    {
        _guard.RequireSchemaForDdl();
        return base.EnsureCreatedAsync(cancellationToken);
    }

    public override void CreateTables()
    {
        _guard.ValidateCurrentSchema();
        base.CreateTables();
    }

    public override async Task CreateTablesAsync(CancellationToken cancellationToken = default)
    {
        await _guard.ValidateCurrentSchemaAsync(cancellationToken).ConfigureAwait(false);
        await base.CreateTablesAsync(cancellationToken).ConfigureAwait(false);
    }

    public override string GenerateCreateScript()
    {
        _guard.RequireSchemaForDdl();
        return base.GenerateCreateScript();
    }

    private string ReadCurrentSchema()
    {
        using var command = Dependencies.Connection.DbConnection.CreateCommand();
        command.CommandText = KingbaseSchemaGuard.CurrentSchemaSql(_mode);
        command.Transaction = Dependencies.Connection.CurrentTransaction?.GetDbTransaction();
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException("The server did not return a current schema.");
    }

    private async Task<string> ReadCurrentSchemaAsync(CancellationToken cancellationToken)
    {
        await using var command = Dependencies.Connection.DbConnection.CreateCommand();
        command.CommandText = KingbaseSchemaGuard.CurrentSchemaSql(_mode);
        command.Transaction = Dependencies.Connection.CurrentTransaction?.GetDbTransaction();
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToString(value, CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException("The server did not return a current schema.");
    }

    private bool SchemaHasTables(string schema)
    {
        using var command = CreateHasTablesCommand(schema);
        var value = command.ExecuteScalar();
        return value is true or 1 or (byte)1 or (short)1 or (long)1;
    }

    private async Task<bool> SchemaHasTablesAsync(string schema, CancellationToken cancellationToken)
    {
        await using var command = CreateHasTablesCommand(schema);
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is true or 1 or (byte)1 or (short)1 or (long)1;
    }

    private DbCommand CreateHasTablesCommand(string schema)
    {
        var command = Dependencies.Connection.DbConnection.CreateCommand();
        command.CommandText =
            "SELECT EXISTS (SELECT 1 FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = @kingbase_schema AND c.relkind IN ('r', 'p'))";
        command.Transaction = Dependencies.Connection.CurrentTransaction?.GetDbTransaction();
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@kingbase_schema";
        parameter.DbType = DbType.String;
        parameter.Value = schema;
        command.Parameters.Add(parameter);
        return command;
    }
}
