using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

/// <summary>
///     Base relational type mapping for KingbaseES; concrete per-mode types are emitted by compiled models.
/// </summary>
public abstract class KingbaseTypeMapping : RelationalTypeMapping
{
    private readonly KingbaseStoreType _spec;
    private readonly KingbaseCompatibilityMode _mode;

    internal KingbaseCompatibilityMode Mode => _mode;

    private protected KingbaseTypeMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        KingbaseStoreType spec,
        DbType dbType,
        int? size = null,
        int? precision = null,
        int? scale = null,
        bool fixedLength = false,
        bool unicode = false,
        KingbaseCompatibilityMode mode = KingbaseCompatibilityMode.PostgreSql)
        : this(
            new RelationalTypeMappingParameters(
                new CoreTypeMappingParameters(clrType),
                spec.StoreType,
                StoreTypePostfix.None,
                dbType,
                unicode: unicode,
                size: size,
                fixedLength: fixedLength,
                precision: precision,
                scale: scale),
            spec,
            mode)
    {
    }

    private protected KingbaseTypeMapping(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec,
        KingbaseCompatibilityMode mode)
        : base(parameters)
    {
        _spec = spec;
        _mode = mode;
    }

    /// <inheritdoc />
    protected override RelationalTypeMapping Clone(RelationalTypeMappingParameters parameters)
    {
        var spec = KingbaseStoreType.TryParse(parameters.StoreType, out var parsed) ? parsed : _spec;
        return CloneCore(parameters, spec);
    }

    private protected abstract RelationalTypeMapping CloneCore(
        RelationalTypeMappingParameters parameters,
        KingbaseStoreType spec);

    internal static KingbaseTypeMapping Create(
        KingbaseCompatibilityMode mode,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        KingbaseStoreType spec,
        DbType dbType,
        int? size = null,
        int? precision = null,
        int? scale = null,
        bool fixedLength = false,
        bool unicode = false)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql => new KingbasePostgreSqlTypeMapping(
                clrType, spec, dbType, size, precision, scale, fixedLength, unicode),
            KingbaseCompatibilityMode.Oracle => new KingbaseOracleTypeMapping(
                clrType, spec, dbType, size, precision, scale, fixedLength, unicode),
            KingbaseCompatibilityMode.MySql => new KingbaseMySqlTypeMapping(
                clrType, spec, dbType, size, precision, scale, fixedLength, unicode),
            KingbaseCompatibilityMode.SqlServer => new KingbaseSqlServerTypeMapping(
                clrType, spec, dbType, size, precision, scale, fixedLength, unicode),
            _ => throw new NotSupportedException($"Unsupported compatibility mode '{mode}'.")
        };

    /// <inheritdoc />
    protected override void ConfigureParameter(DbParameter parameter)
    {
        base.ConfigureParameter(parameter);

        if (parameter is not KingbaseConnector.KingbaseParameter kingbaseParameter)
        {
            throw new InvalidOperationException("Kingbase parameters must be KingbaseConnector.KingbaseParameter instances.");
        }

        kingbaseParameter.KingbaseDbType = _mode == KingbaseCompatibilityMode.SqlServer
            && _spec.Base == "timestamp without time zone"
                ? KingbaseConnector.KingbaseDbType.SqlServerDateTime2
                : _spec.Base switch
        {
            "boolean" => KingbaseConnector.KingbaseDbType.Boolean,
            "smallint" => KingbaseConnector.KingbaseDbType.Smallint,
            "integer" => KingbaseConnector.KingbaseDbType.Integer,
            "bigint" => KingbaseConnector.KingbaseDbType.Bigint,
            "numeric" => KingbaseConnector.KingbaseDbType.Numeric,
            "real" => KingbaseConnector.KingbaseDbType.Real,
            "double precision" => KingbaseConnector.KingbaseDbType.Double,
            "text" => _mode == KingbaseCompatibilityMode.Oracle && StoreType == "clob"
                ? KingbaseConnector.KingbaseDbType.Clob
                : KingbaseConnector.KingbaseDbType.Text,
            "character varying" => KingbaseConnector.KingbaseDbType.Varchar,
            "character" => KingbaseConnector.KingbaseDbType.Char,
            "bytea" => _mode == KingbaseCompatibilityMode.Oracle && StoreType == "blob"
                ? KingbaseConnector.KingbaseDbType.Blob
                : KingbaseConnector.KingbaseDbType.Bytea,
            "uuid" => KingbaseConnector.KingbaseDbType.Uuid,
            "date" => _mode == KingbaseCompatibilityMode.SqlServer
                ? KingbaseConnector.KingbaseDbType.SqlServerDate
                : KingbaseConnector.KingbaseDbType.Date,
            "time without time zone" => KingbaseConnector.KingbaseDbType.Time,
            "timestamp without time zone" => KingbaseConnector.KingbaseDbType.Timestamp,
            "timestamp with time zone" => KingbaseConnector.KingbaseDbType.TimestampTz,
            "interval" => KingbaseConnector.KingbaseDbType.Interval,
            _ => throw new NotSupportedException($"The store type '{StoreType}' is not supported.")
        };

        if (_spec.Base == "numeric" && Precision is { } precision)
        {
            parameter.Precision = checked((byte)precision);
            parameter.Scale = checked((byte)(Scale ?? 0));
        }
    }

    /// <inheritdoc />
    public override DbParameter CreateParameter(
        DbCommand command,
        string name,
        object? value,
        bool? nullable = null,
        ParameterDirection direction = ParameterDirection.Input)
    {
        var parameter = command.CreateParameter();
        parameter.Direction = direction;
        parameter.ParameterName = name;

        if (direction.HasFlag(ParameterDirection.Input))
        {
            value = NormalizeValue(value);
            if (Converter is not null && value is not null)
            {
                value = Converter.ConvertToProvider(value);
            }

            if (_spec.Base == "timestamp with time zone" && value is DateTimeOffset instant)
            {
                value = instant.ToUniversalTime();
            }

            ValidateProviderValue(value, normalizeInstant: true);
            parameter.Value = value ?? DBNull.Value;
        }

        if (nullable.HasValue)
        {
            parameter.IsNullable = nullable.Value;
        }

        if (DbType.HasValue)
        {
            parameter.DbType = DbType.Value;
        }

        ConfigureParameter(parameter);
        return parameter;
    }

    /// <inheritdoc />
    protected override string GenerateNonNullSqlLiteral(object value)
    {
        object? converted = value;
        if (Converter is not null && !Converter.ProviderClrType.IsInstanceOfType(converted))
        {
            converted = Converter.ConvertToProvider(converted);
        }

        var providerValue = converted
            ?? throw new InvalidOperationException("The value converter returned null for a non-null SQL literal.");
        if (_spec.Base == "numeric"
            && providerValue is sbyte or byte or short or ushort or int or uint or long or ulong or float or double)
        {
            providerValue = Convert.ToDecimal(providerValue, CultureInfo.InvariantCulture);
        }

        ValidateProviderValue(providerValue, normalizeInstant: false);
        return _spec.Base switch
        {
            "boolean" => (bool)providerValue ? "TRUE" : "FALSE",
            "smallint" or "integer" or "bigint" => Convert.ToString(providerValue, CultureInfo.InvariantCulture)!,
            "numeric" => Convert.ToDecimal(providerValue, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            "real" => GenerateFloatingLiteral(providerValue, "real"),
            "double precision" => GenerateFloatingLiteral(providerValue, "double precision"),
            "text" or "character varying" or "character" => GenerateStringLiteral((string)providerValue),
            "bytea" => _mode switch
            {
                KingbaseCompatibilityMode.PostgreSql =>
                    $"decode('{Convert.ToHexString((byte[])providerValue)}','hex')",
                KingbaseCompatibilityMode.Oracle =>
                    $"hextoraw('{Convert.ToHexString((byte[])providerValue)}')",
                KingbaseCompatibilityMode.MySql =>
                    $"X'{Convert.ToHexString((byte[])providerValue)}'",
                KingbaseCompatibilityMode.SqlServer =>
                    $"0x{Convert.ToHexString((byte[])providerValue)}",
                _ => throw new NotSupportedException($"Unsupported compatibility mode '{_mode}'.")
            },
            "uuid" => $"'{((Guid)providerValue).ToString("D", CultureInfo.InvariantCulture)}'",
            "date" => _mode switch
            {
                KingbaseCompatibilityMode.Oracle =>
                    $"DATE '{((DateTime)providerValue).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}'",
                KingbaseCompatibilityMode.SqlServer =>
                    $"CAST('{((DateOnly)providerValue).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}' AS date)",
                _ => $"DATE '{((DateOnly)providerValue).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}'"
            },
            "time without time zone" => _mode == KingbaseCompatibilityMode.SqlServer
                ? $"CAST('{((TimeOnly)providerValue).ToString("HH:mm:ss.ffffff", CultureInfo.InvariantCulture)}' AS time without time zone)"
                : $"TIME '{((TimeOnly)providerValue).ToString("HH:mm:ss.ffffff", CultureInfo.InvariantCulture)}'",
            "timestamp without time zone" => _mode switch
            {
                KingbaseCompatibilityMode.SqlServer =>
                    $"CAST('{((DateTime)providerValue).ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture)}' AS datetime2)",
                // KingbaseES V9 MySQL mode rejects a multi-element IN list of TIMESTAMP literals
                // or bare timestamp casts (SQLSTATE 42846); the column's precise store type is
                // accepted in equality and IN lists.
                KingbaseCompatibilityMode.MySql =>
                    $"CAST('{((DateTime)providerValue).ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture)}' AS {StoreType})",
                _ => $"TIMESTAMP '{((DateTime)providerValue).ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture)}'"
            },
            "timestamp with time zone" => _mode == KingbaseCompatibilityMode.SqlServer
                ? $"CAST('{((DateTimeOffset)providerValue).ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture)}+00' AS timestamptz)"
                : $"TIMESTAMPTZ '{((DateTimeOffset)providerValue).ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture)}+00'",
            "interval" => _mode == KingbaseCompatibilityMode.SqlServer
                ? $"CAST('{((TimeSpan)providerValue).Ticks / 10} microseconds' AS interval)"
                : $"INTERVAL '{((TimeSpan)providerValue).Ticks / 10} microseconds'",
            _ => base.GenerateNonNullSqlLiteral(providerValue)
        };
    }

    private static object? NormalizeValue(object? value)
    {
        if (value is null or DBNull)
        {
            return null;
        }

        if (value is Enum)
        {
            return value;
        }

        return value;
    }

    private string GenerateFloatingLiteral(object value, string storeType)
    {
        var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        if (!double.IsFinite(number) && _mode != KingbaseCompatibilityMode.PostgreSql)
        {
            throw new NotSupportedException(
                $"Non-finite {storeType} literals are not supported in {_mode} mode in P0; the profile must prove server support first.");
        }

        if (double.IsNaN(number))
        {
            return $"CAST('NaN' AS {storeType})";
        }

        if (double.IsPositiveInfinity(number))
        {
            return $"CAST('Infinity' AS {storeType})";
        }

        if (double.IsNegativeInfinity(number))
        {
            return $"CAST('-Infinity' AS {storeType})";
        }

        return number.ToString("R", CultureInfo.InvariantCulture);
    }

    private string GenerateStringLiteral(string value)
    {
        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Kingbase text values cannot contain NUL.", nameof(value));
        }

        var escapedQuotes = value.Replace("'", "''", StringComparison.Ordinal);
        return _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.MySql =>
                "E'" + escapedQuotes.Replace("\\", "\\\\", StringComparison.Ordinal) + "'",
            KingbaseCompatibilityMode.SqlServer =>
                "'" + escapedQuotes + "'",
            _ => "'" + escapedQuotes + "'"
        };
    }

    private void ValidateProviderValue(object? value, bool normalizeInstant)
    {
        if (value is null or DBNull)
        {
            return;
        }

        switch (_spec.Base)
        {
            case "numeric":
                ValidateNumeric((decimal)value);
                break;
            case "smallint":
                ValidateInteger(value, short.MinValue, short.MaxValue);
                break;
            case "integer":
                ValidateInteger(value, int.MinValue, int.MaxValue);
                break;
            case "bigint":
                ValidateInteger(value, long.MinValue, long.MaxValue);
                break;
            case "real":
                if (value is float single && !float.IsFinite(single) && _mode != KingbaseCompatibilityMode.PostgreSql)
                {
                    throw new NotSupportedException(
                        $"Non-finite real parameters are not supported in {_mode} mode in P0; the profile must prove server support first.");
                }

                break;
            case "double precision":
                if (value is double number && !double.IsFinite(number) && _mode != KingbaseCompatibilityMode.PostgreSql)
                {
                    throw new NotSupportedException(
                        $"Non-finite double precision parameters are not supported in {_mode} mode in P0; the profile must prove server support first.");
                }

                break;
            case "text":
            case "character varying":
            case "character":
                if (value is string text)
                {
                    if (text.Contains('\0', StringComparison.Ordinal))
                    {
                        throw new ArgumentException("Kingbase text values cannot contain NUL.", nameof(value));
                    }

                    if (_spec.Size is { } maximumLength && text.Length > maximumLength)
                    {
                        throw new ArgumentOutOfRangeException(
                            nameof(value),
                            $"The text value length {text.Length} exceeds the configured maximum length {maximumLength}.");
                    }
                }

                break;
            case "date":
                if (_mode == KingbaseCompatibilityMode.Oracle)
                {
                    if (value is not DateTime)
                    {
                        throw new ArgumentException("The Oracle date mapping requires a DateTime provider value.", nameof(value));
                    }
                }
                else if (value is not DateOnly)
                {
                    throw new ArgumentException("The date mapping requires a DateOnly value.", nameof(value));
                }

                break;
            case "time without time zone":
                if (value is not TimeOnly timeOnly)
                {
                    throw new ArgumentException("The time mapping requires a TimeOnly value.", nameof(value));
                }

                ValidateFraction(timeOnly.Ticks, Precision ?? 6, nameof(value));
                break;
            case "timestamp without time zone":
                if (value is not DateTime dateTime)
                {
                    throw new ArgumentException("The timestamp mapping requires a DateTime value.", nameof(value));
                }

                if (dateTime.Kind != DateTimeKind.Unspecified)
                {
                    throw new ArgumentException(
                        "Timestamp without time zone requires DateTimeKind.Unspecified; convert the value explicitly.",
                        nameof(value));
                }

                ValidateFraction(dateTime.Ticks, Precision ?? 6, nameof(value));
                break;
            case "timestamp with time zone":
                if (value is not DateTimeOffset dateTimeOffset)
                {
                    throw new ArgumentException("The timestamptz mapping requires a DateTimeOffset value.", nameof(value));
                }

                ValidateFraction(dateTimeOffset.Ticks, Precision ?? 6, nameof(value));
                break;
            case "interval":
                if (value is not TimeSpan duration)
                {
                    throw new ArgumentException("The interval mapping requires a TimeSpan value.", nameof(value));
                }

                ValidateFraction(duration.Ticks, Precision ?? 6, nameof(value));
                break;
        }
    }

    private void ValidateNumeric(decimal value)
    {
        if (Precision is not { } precision)
        {
            return;
        }

        var scale = Scale ?? 0;
        var absolute = decimal.Abs(value);
        var integerPart = decimal.Truncate(absolute);
        var integerDigits = 0;
        while (integerPart >= 1)
        {
            integerPart /= 10;
            integerDigits++;
        }

        if (integerDigits > precision - scale
            || value != decimal.Round(value, Math.Min(scale, 28), MidpointRounding.ToEven))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                $"The decimal value cannot be represented exactly by numeric({precision},{scale}).");
        }
    }

    private static void ValidateInteger(object value, long minimum, long maximum)
    {
        var number = Convert.ToInt64(value, CultureInfo.InvariantCulture);
        if (number < minimum || number > maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "The integer value is outside the target store range.");
        }
    }

    private static void ValidateFraction(long ticks, int precision, string parameterName)
    {
        var factor = 1L;
        for (var i = precision; i < 7; i++)
        {
            factor *= 10;
        }

        if (ticks % factor != 0)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                $"The value has fractional seconds beyond the configured precision {precision}.");
        }
    }
}
