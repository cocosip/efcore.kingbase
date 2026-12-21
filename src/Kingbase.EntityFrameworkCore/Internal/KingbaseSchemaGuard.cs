using System.Data;
using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Internal;

internal sealed class KingbaseSchemaGuard
{
    private readonly IRelationalConnection _connection;
    private readonly KingbaseCompatibilityMode _mode;
    private readonly string? _schema;

    public KingbaseSchemaGuard(
        IRelationalConnection connection,
        KingbaseCompatibilityMode mode,
        string? schema)
    {
        _connection = connection;
        _mode = mode;
        _schema = schema;
    }

    public string? Schema => _schema;

    public string RequireSchemaForDdl()
    {
        if (string.IsNullOrWhiteSpace(_schema))
        {
            throw new InvalidOperationException(
                "Schema-changing operations require EnableKingbaseSchemaManagement(schema). The provider never creates or drops a schema.");
        }

        return _schema;
    }

    public string ResolveSchema(string? schema)
    {
        var scope = RequireSchemaForDdl();
        if (schema is not null && !string.Equals(schema, scope, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The DDL operation targets schema '{schema}', but provider-managed DDL is scoped to '{scope}'. The provider never touches other schemas.");
        }

        return scope;
    }

    public void ValidateCurrentSchema() => ValidateCurrentSchemaAsync(CancellationToken.None).GetAwaiter().GetResult();

    public async Task ValidateCurrentSchemaAsync(CancellationToken cancellationToken = default)
    {
        var expected = RequireSchemaForDdl();
        var opened = false;
        try
        {
            opened = _connection.Open();
            using var command = _connection.DbConnection.CreateCommand();
            command.CommandText = CurrentSchemaSql(_mode);
            command.Transaction = _connection.CurrentTransaction?.GetDbTransaction();
            var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            var actual = value is null or DBNull
                ? null
                : Convert.ToString(value, CultureInfo.InvariantCulture);
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The session current schema '{actual ?? "<none>"}' does not match the opted-in schema '{expected}'. No DDL was executed.");
            }
        }
        finally
        {
            if (opened)
            {
                _connection.Close();
            }
        }
    }

    internal static string CurrentSchemaSql(KingbaseCompatibilityMode mode)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => "SELECT current_schema()",
            KingbaseCompatibilityMode.Oracle => "SELECT SYS_CONTEXT('USERENV','CURRENT_SCHEMA') FROM DUAL",
            KingbaseCompatibilityMode.MySql => "SELECT DATABASE()",
            KingbaseCompatibilityMode.SqlServer => "SELECT SCHEMA_NAME()",
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{mode}'.")
        };
}
