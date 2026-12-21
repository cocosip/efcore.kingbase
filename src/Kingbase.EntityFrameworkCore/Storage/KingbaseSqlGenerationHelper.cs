using System.Text;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

internal sealed class KingbaseSqlGenerationHelper : RelationalSqlGenerationHelper
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseSqlGenerationHelper(
        RelationalSqlGenerationHelperDependencies dependencies,
        KingbaseCompatibilityMode mode)
        : base(dependencies)
    {
        _mode = mode;
    }

    public override string EscapeIdentifier(string identifier)
    {
        RejectNul(identifier);
        return _mode switch
        {
            KingbaseCompatibilityMode.MySql => identifier.Replace("`", "``", StringComparison.Ordinal),
            KingbaseCompatibilityMode.SqlServer => identifier.Replace("]", "]]", StringComparison.Ordinal),
            _ => base.EscapeIdentifier(identifier)
        };
    }

    public override void EscapeIdentifier(StringBuilder builder, string identifier)
    {
        RejectNul(identifier);
        builder.Append(EscapeIdentifier(identifier));
    }

    public override string DelimitIdentifier(string identifier)
        => _mode switch
        {
            KingbaseCompatibilityMode.MySql => $"`{EscapeIdentifier(identifier)}`",
            KingbaseCompatibilityMode.SqlServer => $"[{EscapeIdentifier(identifier)}]",
            _ => base.DelimitIdentifier(identifier)
        };

    public override void DelimitIdentifier(StringBuilder builder, string identifier)
        => builder.Append(DelimitIdentifier(identifier));

    public override string DelimitIdentifier(string name, string? schema)
        => string.IsNullOrEmpty(schema)
            ? DelimitIdentifier(name)
            : DelimitIdentifier(schema) + "." + DelimitIdentifier(name);

    public override string StartTransactionStatement
        => _mode switch
        {
            KingbaseCompatibilityMode.Oracle => "SET TRANSACTION READ WRITE" + StatementTerminator,
            KingbaseCompatibilityMode.SqlServer => "BEGIN TRANSACTION" + StatementTerminator,
            _ => base.StartTransactionStatement
        };

    public override void DelimitIdentifier(StringBuilder builder, string name, string? schema)
    {
        if (!string.IsNullOrEmpty(schema))
        {
            DelimitIdentifier(builder, schema);
            builder.Append('.');
        }

        DelimitIdentifier(builder, name);
    }

    private static void RejectNul(string identifier)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        if (identifier.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("SQL identifiers cannot contain NUL.", nameof(identifier));
        }
    }
}
