using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

internal enum KingbaseNativeKind
{
    Json,
    Jsonb,
    Range,
    Array,
    Enum,
    Composite,
    Domain
}

internal sealed class KingbaseNativeTypeMapping : RelationalTypeMapping
{
    private readonly KingbaseCompatibilityMode _mode;
    private readonly KingbaseNativeKind _kind;
    private readonly string _dataTypeName;
    private readonly Type _clrType;
    private readonly RelationalTypeMapping? _domainInner;

    internal KingbaseNativeKind Kind => _kind;

    internal KingbaseCompatibilityMode Mode => _mode;

    private KingbaseNativeTypeMapping(
        RelationalTypeMappingParameters parameters,
        KingbaseNativeKind kind,
        KingbaseCompatibilityMode mode,
        string dataTypeName,
        Type clrType,
        RelationalTypeMapping? domainInner)
        : base(parameters)
    {
        _kind = kind;
        _mode = mode;
        _dataTypeName = dataTypeName;
        _clrType = clrType;
        _domainInner = domainInner;
    }

    internal static KingbaseNativeTypeMapping Create(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        string storeType,
        DbType? dbType,
        KingbaseNativeKind kind,
        string dataTypeName,
        KingbaseCompatibilityMode mode,
        RelationalTypeMapping? domainInner = null)
        => new(
            new RelationalTypeMappingParameters(
                new CoreTypeMappingParameters(clrType),
                storeType,
                StoreTypePostfix.None,
                dbType,
                unicode: true),
            kind,
            mode,
            dataTypeName,
            clrType,
            domainInner);

    protected override RelationalTypeMapping Clone(RelationalTypeMappingParameters parameters)
        => new KingbaseNativeTypeMapping(
            parameters,
            _kind,
            _mode,
            _dataTypeName,
            _clrType,
            _domainInner);

    public override DbParameter CreateParameter(
        DbCommand command,
        string name,
        object? value,
        bool? nullable = null,
        ParameterDirection direction = ParameterDirection.Input)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (_domainInner is not null)
        {
            var domainValue = value;
            if (Converter is not null && value is not null)
            {
                domainValue = Converter.ConvertToProvider(value);
            }

            return _domainInner.CreateParameter(command, name, domainValue, nullable, direction);
        }

        var parameter = command.CreateParameter();
        if (parameter is not KingbaseParameter kingbaseParameter)
        {
            throw new InvalidOperationException(
                "Kingbase native type parameters require KingbaseConnector.KingbaseParameter instances.");
        }

        parameter.ParameterName = name;
        parameter.Direction = direction;
        if (direction.HasFlag(ParameterDirection.Input))
        {
            var providerValue = value;
            if (Converter is not null && value is not null)
            {
                providerValue = Converter.ConvertToProvider(value);
            }

            ValidateValue(providerValue);
            ConfigureNativeParameter(kingbaseParameter);
            parameter.Value = providerValue ?? DBNull.Value;
        }

        if (nullable.HasValue)
        {
            parameter.IsNullable = nullable.Value;
        }

        return parameter;
    }

    private void ConfigureNativeParameter(KingbaseParameter parameter)
    {
        switch (_kind)
        {
            case KingbaseNativeKind.Json:
                parameter.KingbaseDbType = KingbaseDbType.Json;
                parameter.DataTypeName = "json";
                break;
            case KingbaseNativeKind.Jsonb:
                parameter.KingbaseDbType = KingbaseDbType.Jsonb;
                parameter.DataTypeName = "jsonb";
                break;
            case KingbaseNativeKind.Range:
                parameter.KingbaseDbType = KingbaseDbType.Range;
                parameter.DataTypeName = _dataTypeName;
                break;
            case KingbaseNativeKind.Array:
            case KingbaseNativeKind.Enum:
            case KingbaseNativeKind.Composite:
                parameter.DataTypeName = _dataTypeName;
                break;
        }
    }

    private void ValidateValue(object? value)
    {
        if (value is null)
        {
            return;
        }

        switch (_kind)
        {
            case KingbaseNativeKind.Json:
            case KingbaseNativeKind.Jsonb:
                if (value is not string json)
                {
                    throw new ArgumentException($"The {_kind} mapping requires a string provider value.");
                }

                try
                {
                    using var _ = JsonDocument.Parse(json);
                }
                catch (JsonException exception)
                {
                    throw new ArgumentException("The value is not valid JSON.", nameof(value), exception);
                }

                break;
            case KingbaseNativeKind.Range:
                if (value is not KingbaseRange)
                {
                    throw new ArgumentException("The range mapping requires a KingbaseRange provider value.");
                }

                break;
            case KingbaseNativeKind.Array:
                if (value is not Array array || array.Rank != 1)
                {
                    throw new ArgumentException("The array mapping requires a one-dimensional CLR array.");
                }

                var elementType = _clrType.GetElementType()!;
                foreach (var element in array)
                {
                    if (element is not null && !elementType.IsInstanceOfType(element))
                    {
                        throw new ArgumentException(
                            $"Array elements must be assignable to '{elementType.FullName}'.");
                    }
                }

                break;
            case KingbaseNativeKind.Enum:
                if (!_clrType.IsInstanceOfType(value) || !Enum.IsDefined(_clrType, value))
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        $"The value is not a defined '{_clrType.FullName}' enum member.");
                }

                break;
            case KingbaseNativeKind.Composite:
                if (!_clrType.IsInstanceOfType(value))
                {
                    throw new ArgumentException(
                        $"The composite mapping requires a '{_clrType.FullName}' provider value.");
                }

                break;
        }
    }

    protected override string GenerateNonNullSqlLiteral(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (_kind == KingbaseNativeKind.Domain)
        {
            return _domainInner!.GenerateSqlLiteral(value);
        }

        ValidateValue(value);
        return _kind switch
        {
            KingbaseNativeKind.Json => $"CAST({StringLiteral((string)value)} AS json)",
            KingbaseNativeKind.Jsonb => $"CAST({StringLiteral((string)value)} AS jsonb)",
            KingbaseNativeKind.Range => $"CAST('{((KingbaseRange)value).ToString().Replace("'", "''", StringComparison.Ordinal)}' AS {StoreType})",
            KingbaseNativeKind.Array => $"CAST('{FormatArray((Array)value).Replace("'", "''", StringComparison.Ordinal)}' AS {StoreType})",
            _ => throw new NotSupportedException(
                "Native enum and composite literals are sent as parameters; literal generation is not supported.")
        };
    }

    private string StringLiteral(string value)
        => _mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.MySql
                => "E'" + value.Replace("'", "''", StringComparison.Ordinal)
                    .Replace("\\", "\\\\", StringComparison.Ordinal) + "'",
            _ => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'"
        };

    private static string FormatArray(Array array)
    {
        var builder = new StringBuilder("{");
        var first = true;
        foreach (var element in array)
        {
            if (!first)
            {
                builder.Append(',');
            }

            first = false;
            switch (element)
            {
                case null:
                    builder.Append("NULL");
                    break;
                case string text:
                    builder.Append('"').Append(text
                        .Replace("\\", "\\\\", StringComparison.Ordinal)
                        .Replace("\"", "\\\"", StringComparison.Ordinal)).Append('"');
                    break;
                case bool boolean:
                    builder.Append(boolean ? 't' : 'f');
                    break;
                case DateOnly date:
                    builder.Append(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    break;
                case TimeOnly time:
                    builder.Append(time.ToString("HH:mm:ss.ffffff", CultureInfo.InvariantCulture));
                    break;
                case DateTime dateTime:
                    builder.Append(dateTime.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture));
                    break;
                case DateTimeOffset dateTimeOffset:
                    builder.Append(dateTimeOffset.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.ffffff+00", CultureInfo.InvariantCulture));
                    break;
                case IFormattable formattable:
                    builder.Append(formattable.ToString(null, CultureInfo.InvariantCulture));
                    break;
                default:
                    builder.Append(element.ToString());
                    break;
            }
        }

        return builder.Append('}').ToString();
    }
}
