using System.Text.RegularExpressions;

namespace Kingbase.EntityFrameworkCore.Storage;

internal readonly record struct KingbaseStoreType(
    string Base,
    string StoreType,
    int? Size = null,
    int? Precision = null,
    int? Scale = null,
    bool FixedLength = false)
{
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static bool TryParse(string? storeType, out KingbaseStoreType result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(storeType))
        {
            return false;
        }

        var text = Whitespace.Replace(storeType.Trim(), " ").ToLowerInvariant();

        switch (text)
        {
            case "boolean":
            case "bool":
                result = new KingbaseStoreType("boolean", "boolean");
                return true;
            case "smallint":
            case "int2":
                result = new KingbaseStoreType("smallint", "smallint");
                return true;
            case "integer":
            case "int":
            case "int4":
                result = new KingbaseStoreType("integer", "integer");
                return true;
            case "bigint":
            case "int8":
                result = new KingbaseStoreType("bigint", "bigint");
                return true;
            case "real":
            case "float4":
                result = new KingbaseStoreType("real", "real");
                return true;
            case "double precision":
            case "float8":
                result = new KingbaseStoreType("double precision", "double precision");
                return true;
            case "text":
                result = new KingbaseStoreType("text", "text");
                return true;
            case "clob":
                result = new KingbaseStoreType("clob", "clob");
                return true;
            case "blob":
                result = new KingbaseStoreType("blob", "blob");
                return true;
            case "bytea":
                result = new KingbaseStoreType("bytea", "bytea");
                return true;
            case "uuid":
                result = new KingbaseStoreType("uuid", "uuid");
                return true;
            case "date":
                result = new KingbaseStoreType("date", "date");
                return true;
        }

        var match = Regex.Match(
            text,
            @"\A(?:numeric|decimal|number)(?:\((?<p>\d+)(?:,(?<s>\d+))?\))?\z",
            RegexOptions.CultureInvariant);
        if (match.Success)
        {
            var precision = ReadInt(match.Groups["p"]);
            var scale = ReadInt(match.Groups["s"]);
            if (precision is not null)
            {
                if (precision is < 1 or > 38)
                {
                    throw new ArgumentOutOfRangeException(nameof(storeType), "Numeric precision must be between 1 and 38.");
                }

                scale ??= 0;
                if (scale < 0 || scale > precision)
                {
                    throw new ArgumentOutOfRangeException(nameof(storeType), "Numeric scale must be between 0 and the precision.");
                }
            }

            var declaration = precision is null
                ? "numeric"
                : scale is null || !match.Groups["s"].Success
                    ? $"numeric({precision})"
                    : $"numeric({precision},{scale})";
            result = new KingbaseStoreType("numeric", declaration, Precision: precision, Scale: scale);
            return true;
        }

        match = Regex.Match(text, @"\A(?<name>character varying|varchar|varchar2)(?:\((?<n>\d+)\))?\z", RegexOptions.CultureInvariant);
        if (match.Success)
        {
            var size = ReadInt(match.Groups["n"]);
            if (size is not null && size < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(storeType), "Text length must be at least 1.");
            }

            result = size is null
                ? new KingbaseStoreType("text", "text")
                : new KingbaseStoreType("character varying", $"character varying({size})", Size: size);
            return true;
        }

        match = Regex.Match(text, @"\A(?:character|char|bpchar)\((?<n>\d+)\)\z", RegexOptions.CultureInvariant);
        if (match.Success)
        {
            var size = ReadInt(match.Groups["n"])!.Value;
            if (size < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(storeType), "Text length must be at least 1.");
            }

            result = new KingbaseStoreType("character", $"character({size})", Size: size, FixedLength: true);
            return true;
        }

        match = Regex.Match(
            text,
            @"\Atime(?:\((?<p>\d+)\))?(?: without time zone)?\z",
            RegexOptions.CultureInvariant);
        if (match.Success)
        {
            var precision = ValidateTemporalPrecision(ReadInt(match.Groups["p"]), nameof(storeType));
            result = new KingbaseStoreType(
                "time without time zone",
                precision is null ? "time without time zone" : $"time({precision}) without time zone",
                Precision: precision);
            return true;
        }

        match = Regex.Match(
            text,
            @"\Atimestamp(?:\((?<p>\d+)\))?(?:\s+without\s+time\s+zone)?\z",
            RegexOptions.CultureInvariant);
        if (match.Success)
        {
            var precision = ValidateTemporalPrecision(ReadInt(match.Groups["p"]), nameof(storeType));
            result = new KingbaseStoreType(
                "timestamp without time zone",
                precision is null ? "timestamp without time zone" : $"timestamp({precision}) without time zone",
                Precision: precision);
            return true;
        }

        match = Regex.Match(text, @"\Adatetime2(?:\((?<p>\d+)\))?\z", RegexOptions.CultureInvariant);
        if (match.Success)
        {
            var precision = ValidateTemporalPrecision(ReadInt(match.Groups["p"]), nameof(storeType));
            result = new KingbaseStoreType(
                "datetime2",
                precision is null ? "datetime2" : $"datetime2({precision})",
                Precision: precision);
            return true;
        }

        match = Regex.Match(
            text,
            @"\Atimestamp(?:\((?<p>\d+)\))?\s+with\s+time\s+zone\z|\Atimestamptz(?:\((?<p>\d+)\))?\z",
            RegexOptions.CultureInvariant);
        if (match.Success)
        {
            var precision = ValidateTemporalPrecision(ReadInt(match.Groups["p"]), nameof(storeType));
            result = new KingbaseStoreType(
                "timestamp with time zone",
                precision is null ? "timestamp with time zone" : $"timestamp({precision}) with time zone",
                Precision: precision);
            return true;
        }

        match = Regex.Match(text, @"\Ainterval(?:\((?<p>\d+)\))?\z", RegexOptions.CultureInvariant);
        if (match.Success)
        {
            var precision = ValidateTemporalPrecision(ReadInt(match.Groups["p"]), nameof(storeType));
            result = new KingbaseStoreType(
                "interval",
                precision is null ? "interval" : $"interval({precision})",
                Precision: precision);
            return true;
        }

        return false;
    }

    internal static int? ValidateTemporalPrecision(int? precision, string parameterName)
    {
        if (precision is < 0 or > 6)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Temporal precision must be between 0 and 6.");
        }

        return precision;
    }

    private static int? ReadInt(Group group)
        => group.Success && int.TryParse(group.Value, out var value) ? value : null;
}
