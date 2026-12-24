using System.Globalization;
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

    public override string GenerateParameterName(string name)
        => base.GenerateParameterName(NormalizeParameterName(name));

    public override void GenerateParameterName(StringBuilder builder, string name)
        => base.GenerateParameterName(builder, NormalizeParameterName(name));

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

    private static string NormalizeParameterName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var candidate = name.Length > 0 && name[0] == '@' ? name.Substring(1) : name;
        if (candidate.Length == 0)
        {
            return "_";
        }

        // EF can generate query parameter names from compiler-hoisted closure names
        // (for example 8__locals1_parent_Id) or Unicode identifiers. KingbaseConnector's
        // plan grammar only accepts identifiers that start with ASCII letter/underscore and
        // contain ASCII letters/digits/underscores, so encode non-conforming names consistently
        // for both DbParameter names and SQL placeholders.
        var valid = IsParameterNameStart(candidate[0]);
        for (var index = 1; index < candidate.Length; index++)
        {
            valid &= IsParameterNamePart(candidate[index]);
        }

        if (valid)
        {
            return candidate;
        }

        var builder = new StringBuilder(candidate.Length + 8);
        builder.Append("__kb_");
        foreach (var character in candidate)
        {
            if (IsParameterNamePart(character))
            {
                builder.Append(character);
            }
            else
            {
                builder.Append('_').Append(((int)character).ToString("X4", CultureInfo.InvariantCulture)).Append('_');
            }
        }

        return builder.ToString();
    }

    private static bool IsParameterNameStart(char character)
        => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';

    private static bool IsParameterNamePart(char character)
        => IsParameterNameStart(character) || character is >= '0' and <= '9';
}
