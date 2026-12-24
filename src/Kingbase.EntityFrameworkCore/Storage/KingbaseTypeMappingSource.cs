using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Kingbase.EntityFrameworkCore.Storage;

internal sealed class KingbaseTypeMappingSource : RelationalTypeMappingSource
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseTypeMappingSource(
        TypeMappingSourceDependencies dependencies,
        RelationalTypeMappingSourceDependencies relationalDependencies,
        KingbaseCompatibilityMode mode)
        : base(dependencies, relationalDependencies)
    {
        _mode = mode;
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2072",
        Justification = "EF's mapping-info contract supplies model CLR types; native mappings inspect only enum/array metadata.")]
    protected override RelationalTypeMapping? FindMapping(in RelationalTypeMappingInfo mappingInfo)
    {
        var clrType = mappingInfo.ClrType is { } declared
            ? Nullable.GetUnderlyingType(declared) ?? declared
            : null;

        if (clrType is not null && !string.IsNullOrWhiteSpace(mappingInfo.StoreTypeName))
        {
            var nativeMapping = TryCreateNativeMapping(clrType, mappingInfo.StoreTypeName.Trim());
            if (nativeMapping is not null)
            {
                return nativeMapping;
            }
        }

        KingbaseStoreType? explicitSpec = null;
        if (!string.IsNullOrWhiteSpace(mappingInfo.StoreTypeName))
        {
            if (!KingbaseStoreType.TryParse(mappingInfo.StoreTypeName, out var parsed))
            {
                throw new NotSupportedException(
                    $"The store type '{mappingInfo.StoreTypeName}' is not supported by the Kingbase EF Core provider in P0.");
            }

            explicitSpec = parsed;
        }

        if (clrType is null)
        {
            if (explicitSpec is not { } lookupSpec)
            {
                return null;
            }

            var lookupClrType = DefaultClrType(lookupSpec.Base);
            return _mode == KingbaseCompatibilityMode.Oracle
                ? FindOracleMapping(lookupClrType, lookupSpec, mappingInfo)
                : CreateFromStoreType(lookupClrType, lookupSpec, mappingInfo);
        }

        if (_mode == KingbaseCompatibilityMode.Oracle)
        {
            return FindOracleMapping(clrType, explicitSpec, mappingInfo);
        }

        return clrType switch
        {
            var type when type == typeof(bool) => CreateBoolean(explicitSpec, mappingInfo),
            var type when type == typeof(sbyte) => CreateUnsignedOrSmallInteger<sbyte, short>(
                explicitSpec, mappingInfo, "smallint", DbType.Int16,
                value => (short)value, value => checked((sbyte)value)),
            var type when type == typeof(byte) => CreateUnsignedOrSmallInteger<byte, short>(
                explicitSpec, mappingInfo, "smallint", DbType.Int16,
                value => (short)value, value => checked((byte)value)),
            var type when type == typeof(short) => CreateSmallInteger(explicitSpec, mappingInfo),
            var type when type == typeof(ushort) => CreateUnsignedOrSmallInteger<ushort, int>(
                explicitSpec, mappingInfo, "integer", DbType.Int32,
                value => (int)value, value => checked((ushort)value)),
            var type when type == typeof(int) => CreateInteger(explicitSpec, mappingInfo),
            var type when type == typeof(uint) => CreateUnsignedOrSmallInteger<uint, long>(
                explicitSpec, mappingInfo, "bigint", DbType.Int64,
                value => (long)value, value => checked((uint)value)),
            var type when type == typeof(long) => CreateBigInteger(explicitSpec, mappingInfo),
            var type when type == typeof(ulong) => CreateUlong(explicitSpec, mappingInfo),
            var type when type == typeof(decimal) => CreateDecimal(explicitSpec, mappingInfo),
            var type when type == typeof(float) => CreateFloating(explicitSpec, mappingInfo, typeof(float), DbType.Single, "real"),
            var type when type == typeof(double) => CreateFloating(explicitSpec, mappingInfo, typeof(double), DbType.Double, "double precision"),
            var type when type == typeof(string) => CreateString(explicitSpec, mappingInfo),
            var type when type == typeof(byte[]) => CreateBinary(explicitSpec, mappingInfo),
            var type when type == typeof(Guid) => CreateGuid(explicitSpec, mappingInfo),
            var type when type == typeof(DateOnly) => CreateDateOnly(explicitSpec, mappingInfo),
            var type when type == typeof(TimeOnly) => CreateTimeOnly(explicitSpec, mappingInfo),
            var type when type == typeof(DateTime) => CreateDateTime(explicitSpec, mappingInfo),
            var type when type == typeof(DateTimeOffset) => CreateDateTimeOffset(explicitSpec, mappingInfo),
            var type when type == typeof(TimeSpan) => CreateTimeSpan(explicitSpec, mappingInfo),
            _ => null
        };
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "EF's unannotated FindMapping base contract supplies mapped CLR types; collection detection only inspects implemented interfaces.")]
    public override RelationalTypeMapping? FindMapping(
        Type type,
        IModel model,
        CoreTypeMapping? elementMapping = null)
    {
        var collection = TryCreateCollectionMapping(type, model, elementMapping);
        return collection ?? base.FindMapping(type, model, elementMapping);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "EF's unannotated FindMapping base contract supplies mapped CLR types; collection detection only inspects implemented interfaces.")]
    public override RelationalTypeMapping? FindMapping(Type type)
    {
        var collection = TryCreateCollectionMapping(type, model: null, elementMapping: null);
        return collection ?? base.FindMapping(type);
    }

    private RelationalTypeMapping? TryCreateCollectionMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.Interfaces)]
        Type type,
        IModel? model,
        CoreTypeMapping? elementMapping)
    {
        var unwrapped = Nullable.GetUnderlyingType(type) ?? type;
        if (unwrapped == typeof(string) || unwrapped == typeof(byte[]) || unwrapped == typeof(byte))
        {
            return null;
        }

        Type? elementType;
        if (unwrapped.IsArray)
        {
            elementType = unwrapped.GetElementType();
        }
        else
        {
            var enumerable = unwrapped.IsGenericType
                && unwrapped.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                    ? unwrapped
                    : unwrapped.GetInterfaces().FirstOrDefault(
                        candidate => candidate.IsGenericType
                            && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>));
            elementType = enumerable?.GetGenericArguments()[0];
        }

        if (elementType is null)
        {
            return null;
        }

        var resolvedElement = elementMapping as RelationalTypeMapping
            ?? (model is null
                ? FindMapping(elementType)
                : FindMapping(elementType, model));
        return resolvedElement is null
            ? null
            : new KingbasePrimitiveCollectionMapping(unwrapped, resolvedElement);
    }

    protected override string? ParseStoreTypeName(
        string? storeTypeName,
        ref bool? unicode,
        ref int? size,
        ref int? precision,
        ref int? scale)
    {
        if (storeTypeName is not null && KingbaseStoreType.TryParse(storeTypeName, out var spec))
        {
            unicode = null;
            size = spec.Size;
            precision = spec.Precision;
            scale = spec.Scale;
            return spec.Base;
        }

        return base.ParseStoreTypeName(storeTypeName, ref unicode, ref size, ref precision, ref scale);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Usage",
        "EF1001",
        Justification = "Collection-to-JSON fallback is an EF extension point that P0 deliberately disables.")]
    protected override RelationalTypeMapping? FindCollectionMapping(
        RelationalTypeMappingInfo info,
        Type modelType,
        Type? providerType,
        CoreTypeMapping? elementMapping)
        => null;

    private static Type DefaultClrType(string storeBase)
        => storeBase switch
        {
            "boolean" => typeof(bool),
            "smallint" => typeof(short),
            "integer" => typeof(int),
            "bigint" => typeof(long),
            "numeric" => typeof(decimal),
            "real" => typeof(float),
            "double precision" => typeof(double),
            "text" or "character varying" or "character" => typeof(string),
            "clob" => typeof(string),
            "bytea" => typeof(byte[]),
            "blob" => typeof(byte[]),
            "uuid" => typeof(Guid),
            "date" => typeof(DateOnly),
            "time without time zone" => typeof(TimeOnly),
            "timestamp without time zone" => typeof(DateTime),
            "datetime2" => typeof(DateTime),
            "timestamp with time zone" => typeof(DateTimeOffset),
            "interval" => typeof(TimeSpan),
            _ => throw new NotSupportedException($"The store type '{storeBase}' is not supported.")
        };

    private RelationalTypeMapping CreateFromStoreType(
        Type clrType,
        KingbaseStoreType spec,
        in RelationalTypeMappingInfo info)
    {
        return clrType switch
        {
            var type when type == typeof(bool) => CreateBoolean(spec, info),
            var type when type == typeof(short) => CreateSmallInteger(spec, info),
            var type when type == typeof(int) => CreateInteger(spec, info),
            var type when type == typeof(long) => CreateBigInteger(spec, info),
            var type when type == typeof(decimal) => CreateDecimal(spec, info),
            var type when type == typeof(float) => CreateFloating(spec, info, typeof(float), DbType.Single, "real"),
            var type when type == typeof(double) => CreateFloating(spec, info, typeof(double), DbType.Double, "double precision"),
            var type when type == typeof(string) => CreateString(spec, info),
            var type when type == typeof(byte[]) => CreateBinary(spec, info),
            var type when type == typeof(Guid) => CreateGuid(spec, info),
            var type when type == typeof(DateOnly) => CreateDateOnly(spec, info),
            var type when type == typeof(TimeOnly) => CreateTimeOnly(spec, info),
            var type when type == typeof(DateTime) => CreateDateTime(spec, info),
            var type when type == typeof(DateTimeOffset) => CreateDateTimeOffset(spec, info),
            var type when type == typeof(TimeSpan) => CreateTimeSpan(spec, info),
            _ => throw new NotSupportedException($"The store type '{spec.StoreType}' is not supported.")
        };
    }

    private RelationalTypeMapping? TryCreateNativeMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        string storeType)
    {
        var normalized = storeType.ToLowerInvariant();
        if (normalized is "json" or "jsonb")
        {
            if (clrType != typeof(string))
            {
                throw new NotSupportedException(
                    $"The store type '{storeType}' is supported only for string properties.");
            }

            return KingbaseNativeTypeMapping.Create(
                clrType,
                normalized,
                DbType.String,
                normalized == "json" ? KingbaseNativeKind.Json : KingbaseNativeKind.Jsonb,
                normalized,
                _mode);
        }

        if (normalized is "int4range" or "int8range" or "numrange" or "tsrange" or "tstzrange" or "daterange")
        {
            if (clrType != typeof(KingbaseConnector.KingbaseRange))
            {
                throw new NotSupportedException(
                    $"The range store type '{storeType}' requires KingbaseConnector.KingbaseRange.");
            }

            return KingbaseNativeTypeMapping.Create(
                clrType,
                normalized,
                null,
                KingbaseNativeKind.Range,
                normalized,
                _mode);
        }

        if (TryParseArrayStoreType(normalized, out var elementClrType, out var canonicalStore, out var catalogType))
        {
            if (!clrType.IsArray || clrType.GetArrayRank() != 1 || clrType.GetElementType() != elementClrType)
            {
                throw new NotSupportedException(
                    $"The array store type '{storeType}' requires a one-dimensional '{elementClrType.Name}[]' property.");
            }

            var ddlStoreType = _mode == KingbaseCompatibilityMode.SqlServer
                ? "_" + catalogType
                : canonicalStore + "[]";
            return KingbaseNativeTypeMapping.Create(
                clrType,
                ddlStoreType,
                null,
                KingbaseNativeKind.Array,
                "_" + catalogType,
                _mode);
        }

        if (TryParseQuotedTypeName(storeType, out var schema, out var name))
        {
            var registryName = schema is null ? name : schema + "." + name;
            if (clrType.IsEnum)
            {
                return KingbaseNativeTypeMapping.Create(
                    clrType,
                    storeType,
                    null,
                    KingbaseNativeKind.Enum,
                    registryName,
                    _mode);
            }

            if (IsBaselineClrType(clrType))
            {
                var inner = FindMapping(new RelationalTypeMappingInfo(type: clrType))
                    ?? throw new NotSupportedException(
                        $"No baseline mapping exists for domain store type '{storeType}' and CLR type '{clrType.Name}'.");
                return KingbaseNativeTypeMapping.Create(
                    clrType,
                    storeType,
                    inner.DbType,
                    KingbaseNativeKind.Domain,
                    storeType,
                    _mode,
                    inner);
            }

            return KingbaseNativeTypeMapping.Create(
                clrType,
                storeType,
                null,
                KingbaseNativeKind.Composite,
                registryName,
                _mode);
        }

        return null;
    }

    private static bool IsBaselineClrType(Type clrType)
        => clrType == typeof(bool)
            || clrType == typeof(sbyte)
            || clrType == typeof(byte)
            || clrType == typeof(short)
            || clrType == typeof(ushort)
            || clrType == typeof(int)
            || clrType == typeof(uint)
            || clrType == typeof(long)
            || clrType == typeof(ulong)
            || clrType == typeof(decimal)
            || clrType == typeof(float)
            || clrType == typeof(double)
            || clrType == typeof(string)
            || clrType == typeof(byte[])
            || clrType == typeof(Guid)
            || clrType == typeof(DateOnly)
            || clrType == typeof(TimeOnly)
            || clrType == typeof(DateTime)
            || clrType == typeof(DateTimeOffset)
            || clrType == typeof(TimeSpan);

    private static bool TryParseQuotedTypeName(string storeType, out string? schema, out string name)
    {
        schema = null;
        name = string.Empty;
        var index = 0;
        if (!TryReadQuotedIdentifier(storeType, ref index, out var first))
        {
            return false;
        }

        if (index == storeType.Length)
        {
            name = first;
            return true;
        }

        if (storeType[index] != '.')
        {
            return false;
        }

        index++;
        if (!TryReadQuotedIdentifier(storeType, ref index, out var second) || index != storeType.Length)
        {
            return false;
        }

        schema = first;
        name = second;
        return true;
    }

    private static bool TryReadQuotedIdentifier(string text, ref int index, out string identifier)
    {
        identifier = string.Empty;
        if (index >= text.Length || text[index] != '"')
        {
            return false;
        }

        index++;
        var builder = new System.Text.StringBuilder();
        while (index < text.Length)
        {
            if (text[index] == '"')
            {
                if (index + 1 < text.Length && text[index + 1] == '"')
                {
                    builder.Append('"');
                    index += 2;
                    continue;
                }

                index++;
                identifier = builder.ToString();
                return identifier.Length > 0;
            }

            builder.Append(text[index++]);
        }

        return false;
    }

    private static bool TryParseArrayStoreType(
        string storeType,
        out Type elementClrType,
        out string canonicalStore,
        out string catalogType)
    {
        elementClrType = null!;
        canonicalStore = string.Empty;
        catalogType = string.Empty;
        string elementName;
        if (storeType.EndsWith("[]", StringComparison.Ordinal))
        {
            elementName = storeType[..^2].Trim();
        }
        else if (storeType.StartsWith("_", StringComparison.Ordinal))
        {
            elementName = storeType[1..];
        }
        else
        {
            return false;
        }

        var definition = elementName switch
        {
            "smallint" or "int2" => (typeof(short), "smallint", "int2"),
            "integer" or "int" or "int4" => (typeof(int), "integer", "int4"),
            "bigint" or "int8" => (typeof(long), "bigint", "int8"),
            "boolean" or "bool" => (typeof(bool), "boolean", "bool"),
            "text" => (typeof(string), "text", "text"),
            "character varying" or "varchar" => (typeof(string), "character varying", "varchar"),
            "real" or "float4" => (typeof(float), "real", "float4"),
            "double precision" or "float8" => (typeof(double), "double precision", "float8"),
            "numeric" => (typeof(decimal), "numeric", "numeric"),
            "uuid" => (typeof(Guid), "uuid", "uuid"),
            "date" => (typeof(DateOnly), "date", "date"),
            "time without time zone" or "time" => (typeof(TimeOnly), "time without time zone", "time"),
            "timestamp without time zone" or "timestamp" => (typeof(DateTime), "timestamp without time zone", "timestamp"),
            "timestamp with time zone" or "timestamptz" => (typeof(DateTimeOffset), "timestamp with time zone", "timestamptz"),
            "interval" => (typeof(TimeSpan), "interval", "interval"),
            _ => default
        };
        if (definition.Item1 is null)
        {
            return false;
        }

        (elementClrType, canonicalStore, catalogType) = definition;
        return true;
    }

    private RelationalTypeMapping? FindOracleMapping(
        Type clrType,
        KingbaseStoreType? explicitSpec,
        in RelationalTypeMappingInfo info)
    {
        if (clrType == typeof(bool))
        {
            RequireNoFacets(info, "Oracle boolean");
            if (explicitSpec is null || explicitSpec.Value.Base == "boolean")
            {
                return CreateMapping(typeof(bool), new KingbaseStoreType("boolean", "boolean"), DbType.Boolean);
            }

            if (explicitSpec is { } boolSpec
                && boolSpec.Base is not ("boolean" or "numeric"))
            {
                throw new NotSupportedException($"The store type '{boolSpec.StoreType}' is not supported for bool in Oracle mode.");
            }

            var numeric = new KingbaseStoreType("numeric", "number(1)", Precision: 1, Scale: 0);
            var mapping = CreateMapping(typeof(decimal), numeric, DbType.Decimal, precision: 1, scale: 0);
            return (RelationalTypeMapping)mapping.WithComposedConverter(
                new ValueConverter<bool, decimal>(value => value ? 1m : 0m, value => OracleBooleanFromNumeric(value)));
        }

        if (clrType == typeof(sbyte))
        {
            if (explicitSpec is { } spec && spec.Base is "numeric" or "decimal" or "number")
            {
                return CreateOracleInteger<sbyte>(info, explicitSpec, 5, value => value, value => checked((sbyte)value));
            }

            return CreateOracleNativeInteger<sbyte, short>(info, explicitSpec, "smallint", DbType.Int16, value => (short)value, value => checked((sbyte)value));
        }

        if (clrType == typeof(byte))
        {
            if (explicitSpec is { } spec && spec.Base is "numeric" or "decimal" or "number")
            {
                return CreateOracleInteger<byte>(info, explicitSpec, 5, value => value, value => checked((byte)value));
            }

            return CreateOracleNativeInteger<byte, short>(info, explicitSpec, "smallint", DbType.Int16, value => (short)value, value => checked((byte)value));
        }

        if (clrType == typeof(short))
        {
            if (explicitSpec is { } spec && spec.Base is "numeric" or "decimal" or "number")
            {
                return CreateOracleInteger<short>(info, explicitSpec, 5, value => value, value => checked((short)value));
            }

            return CreateOracleNativeInteger<short, short>(info, explicitSpec, "smallint", DbType.Int16, value => value, value => value);
        }

        if (clrType == typeof(ushort))
        {
            if (explicitSpec is { } spec && spec.Base is "numeric" or "decimal" or "number")
            {
                return CreateOracleInteger<ushort>(info, explicitSpec, 10, value => value, value => checked((ushort)value));
            }

            return CreateOracleNativeInteger<ushort, int>(info, explicitSpec, "integer", DbType.Int32, value => value, value => checked((ushort)value));
        }

        if (clrType == typeof(int))
        {
            if (explicitSpec is { } spec && spec.Base is "numeric" or "decimal" or "number")
            {
                return CreateOracleInteger<int>(info, explicitSpec, 10, value => value, value => checked((int)value));
            }

            return CreateOracleNativeInteger<int, int>(info, explicitSpec, "integer", DbType.Int32, value => value, value => value);
        }

        if (clrType == typeof(uint))
        {
            if (explicitSpec is { } spec && spec.Base is "numeric" or "decimal" or "number")
            {
                return CreateOracleInteger<uint>(info, explicitSpec, 19, value => value, value => checked((uint)value));
            }

            return CreateOracleNativeInteger<uint, long>(info, explicitSpec, "bigint", DbType.Int64, value => value, value => checked((uint)value));
        }

        if (clrType == typeof(long))
        {
            if (explicitSpec is { } spec && spec.Base is "numeric" or "decimal" or "number")
            {
                return CreateOracleInteger<long>(info, explicitSpec, 19, value => value, value => checked((long)value));
            }

            return CreateOracleNativeInteger<long, long>(info, explicitSpec, "bigint", DbType.Int64, value => value, value => value);
        }

        if (clrType == typeof(ulong))
        {
            return CreateOracleInteger<ulong>(info, explicitSpec, 20, value => (decimal)value, value => checked((ulong)value));
        }

        if (clrType == typeof(decimal))
        {
            return CreateOracleDecimal(explicitSpec, info);
        }

        if (clrType == typeof(float))
        {
            return CreateFloating(explicitSpec, info, typeof(float), DbType.Single, "real");
        }

        if (clrType == typeof(double))
        {
            return CreateFloating(explicitSpec, info, typeof(double), DbType.Double, "double precision");
        }

        if (clrType == typeof(string))
        {
            return CreateOracleString(explicitSpec, info);
        }

        if (clrType == typeof(byte[]))
        {
            if (explicitSpec is { } binarySpec && binarySpec.Base is not ("bytea" or "blob"))
            {
                throw new NotSupportedException($"The store type '{binarySpec.StoreType}' is not supported for byte[] in Oracle mode.");
            }

            if (info.Size is not null || info.IsFixedLength == true || info.Precision is not null || info.Scale is not null)
            {
                throw new NotSupportedException("Oracle blobs cannot enforce length, fixed-length, precision or scale facets in P0.");
            }

            return CreateMapping(typeof(byte[]), new KingbaseStoreType("bytea", "blob"), DbType.Binary);
        }

        if (clrType == typeof(Guid))
        {
            if (explicitSpec is { } guidSpec
                && guidSpec.Base != "uuid"
                && !(guidSpec.Base == "character" && guidSpec.Size == 36))
            {
                throw new NotSupportedException($"The store type '{guidSpec.StoreType}' is not supported for Guid in Oracle mode.");
            }

            RequireNoFacets(info, "Oracle Guid");
            var mapping = CreateMapping(
                typeof(string),
                new KingbaseStoreType("character", "char(36)", Size: 36, FixedLength: true),
                DbType.StringFixedLength,
                size: 36,
                fixedLength: true,
                unicode: true);
            return (RelationalTypeMapping)mapping.WithComposedConverter(
                new ValueConverter<Guid, string>(
                    value => value.ToString("D", System.Globalization.CultureInfo.InvariantCulture),
                    value => Guid.Parse(value)));
        }

        if (clrType == typeof(DateOnly))
        {
            return CreateDateOnly(explicitSpec, info);
        }

        if (clrType == typeof(TimeOnly))
        {
            return CreateTimeOnly(explicitSpec, info);
        }

        if (clrType == typeof(DateTime))
        {
            return CreateDateTime(explicitSpec, info);
        }

        if (clrType == typeof(DateTimeOffset))
        {
            return CreateDateTimeOffset(explicitSpec, info);
        }

        if (clrType == typeof(TimeSpan))
        {
            return CreateTimeSpan(explicitSpec, info);
        }

        return null;
    }

    private RelationalTypeMapping CreateOracleInteger<TModel>(
        in RelationalTypeMappingInfo info,
        KingbaseStoreType? explicitSpec,
        int precision,
        Expression<Func<TModel, decimal>> toProvider,
        Expression<Func<decimal, TModel>> fromProvider)
    {
        RequireNoFacets(info, "Oracle number");
        if (explicitSpec is not null
            && explicitSpec.Value.Base is not ("smallint" or "integer" or "bigint" or "numeric"))
        {
            throw new NotSupportedException($"The store type '{explicitSpec.Value.StoreType}' is not supported for an Oracle integer mapping.");
        }

        var spec = new KingbaseStoreType("numeric", $"number({precision},0)", Precision: precision, Scale: 0);
        var mapping = CreateMapping(typeof(decimal), spec, DbType.Decimal, precision: precision, scale: 0);
        return (RelationalTypeMapping)mapping.WithComposedConverter(
            new ValueConverter<TModel, decimal>(toProvider, fromProvider));
    }

    private RelationalTypeMapping CreateOracleNativeInteger<TModel,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TProvider>(
        in RelationalTypeMappingInfo info,
        KingbaseStoreType? explicitSpec,
        string storeType,
        DbType dbType,
        Expression<Func<TModel, TProvider>> toProvider,
        Expression<Func<TProvider, TModel>> fromProvider)
    {
        RequireNoFacets(info, "Oracle integer");
        if (explicitSpec is not null && explicitSpec.Value.Base != storeType)
        {
            throw new NotSupportedException($"The store type '{explicitSpec.Value.StoreType}' is not supported for an Oracle {storeType} mapping.");
        }

        var spec = new KingbaseStoreType(storeType, storeType);
        var mapping = CreateMapping(typeof(TProvider), spec, dbType);
        if (typeof(TModel) == typeof(TProvider))
        {
            return mapping;
        }

        return (RelationalTypeMapping)mapping.WithComposedConverter(
            new ValueConverter<TModel, TProvider>(toProvider, fromProvider));
    }

    private RelationalTypeMapping CreateOracleDecimal(
        KingbaseStoreType? explicitSpec,
        in RelationalTypeMappingInfo info)
    {
        if (explicitSpec is { } specValue && specValue.Base is not ("numeric" or "decimal" or "number"))
        {
            throw new NotSupportedException($"The store type '{specValue.StoreType}' is not supported for decimal in Oracle mode.");
        }

        if (info.Size is not null || info.IsFixedLength == true || info.IsUnicode == true)
        {
            throw new NotSupportedException("Oracle numeric mappings do not support text size, fixed-length or Unicode facets.");
        }

        var spec = explicitSpec ?? new KingbaseStoreType("numeric", "number");
        var precision = spec.Precision ?? info.Precision;
        var scale = spec.Precision is not null ? spec.Scale : info.Scale;
        if (precision is null && scale is not null)
        {
            precision = 38;
        }

        if (precision is not null)
        {
            if (precision is < 1 or > 38)
            {
                throw new ArgumentOutOfRangeException(nameof(info), "Oracle NUMBER precision must be between 1 and 38.");
            }

            scale ??= 0;
            if (scale < 0 || scale > precision)
            {
                throw new ArgumentOutOfRangeException(nameof(info), "Oracle NUMBER scale must be between 0 and the precision.");
            }
        }

        var declaration = precision is null ? "number" : $"number({precision},{scale ?? 0})";
        return CreateMapping(
            typeof(decimal),
            new KingbaseStoreType("numeric", declaration, Precision: precision, Scale: scale),
            DbType.Decimal,
            precision: precision,
            scale: scale);
    }

    private RelationalTypeMapping CreateOracleString(
        KingbaseStoreType? explicitSpec,
        in RelationalTypeMappingInfo info)
    {
        if (explicitSpec is { } spec && spec.Base is not ("text" or "character varying" or "character" or "clob"))
        {
            throw new NotSupportedException($"The store type '{spec.StoreType}' is not supported for string in Oracle mode.");
        }

        if (info.Precision is not null || info.Scale is not null)
        {
            throw new NotSupportedException("Text mappings do not support precision or scale.");
        }

        var size = explicitSpec?.Size ?? info.Size;
        var fixedLength = explicitSpec?.Base == "character"
            || explicitSpec is null && info.IsFixedLength == true;
        var isClob = explicitSpec?.Base == "clob"
            || explicitSpec?.Base == "text" && size is null
            || explicitSpec is null && size is null && info.IsFixedLength != true;

        if (explicitSpec is { } clobSpec
            && clobSpec.Base is "text" or "clob"
            && (info.Size is not null || info.IsFixedLength == true))
        {
            throw new NotSupportedException("Oracle CLOB cannot enforce a length or fixed-length facet.");
        }

        if (explicitSpec?.Base == "character varying" && info.IsFixedLength == true)
        {
            throw new NotSupportedException("character varying cannot be configured as fixed length.");
        }

        if (explicitSpec?.Base == "character" && info.IsFixedLength == false)
        {
            throw new NotSupportedException("Oracle char(n) cannot be configured as variable length.");
        }

        if (fixedLength)
        {
            if (size is null)
            {
                throw new NotSupportedException("Fixed-length text requires an explicit length.");
            }

            return CreateMapping(
                typeof(string),
                new KingbaseStoreType("character", $"char({size})", Size: size, FixedLength: true),
                DbType.StringFixedLength,
                size: size,
                fixedLength: true,
                unicode: true);
        }

        if (size is not null)
        {
            return CreateMapping(
                typeof(string),
                new KingbaseStoreType("character varying", $"varchar2({size})", Size: size),
                DbType.String,
                size: size,
                unicode: true);
        }

        if (isClob)
        {
            return CreateMapping(typeof(string), new KingbaseStoreType("text", "clob"), DbType.String, unicode: true);
        }

        throw new NotSupportedException("The text mapping could not be resolved for Oracle mode.");
    }

    private static bool OracleBooleanFromNumeric(decimal value)
        => value switch
        {
            0m => false,
            1m => true,
            _ => throw new InvalidOperationException("An Oracle numeric boolean column must contain 0 or 1.")
        };

    private static void RequireNoFacets(in RelationalTypeMappingInfo info, string target)
    {
        if (info.Size is not null
            || info.Precision is not null
            || info.Scale is not null
            || info.IsFixedLength == true
            || info.IsUnicode == true)
        {
            throw new NotSupportedException($"The CLR type cannot use size, precision, scale, fixed-length or Unicode facets with {target}.");
        }
    }

    private static void RequireStore(in KingbaseStoreType? explicitSpec, string expected, Type clrType)
    {
        if (explicitSpec is { } spec && spec.Base != expected)
        {
            throw new NotSupportedException(
                $"The store type '{spec.StoreType}' is not supported for {clrType.Name} in P0; expected {expected}.");
        }
    }

    private RelationalTypeMapping CreateBoolean(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "boolean", typeof(bool));
        if (explicitSpec is not null)
        {
            RequireNoFacets(info, "boolean");
        }
        else
        {
            RequireNoFacets(info, "boolean");
        }

        return CreateMapping(typeof(bool), new KingbaseStoreType("boolean", "boolean"), DbType.Boolean);
    }

    private RelationalTypeMapping CreateSmallInteger(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "smallint", typeof(short));
        RequireNoFacets(info, "smallint");
        return CreateMapping(typeof(short), new KingbaseStoreType("smallint", "smallint"), DbType.Int16);
    }

    private RelationalTypeMapping CreateInteger(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "integer", typeof(int));
        RequireNoFacets(info, "integer");
        return CreateMapping(typeof(int), new KingbaseStoreType("integer", "integer"), DbType.Int32);
    }

    private RelationalTypeMapping CreateBigInteger(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "bigint", typeof(long));
        RequireNoFacets(info, "bigint");
        return CreateMapping(typeof(long), new KingbaseStoreType("bigint", "bigint"), DbType.Int64);
    }

    private RelationalTypeMapping CreateUnsignedOrSmallInteger<TModel,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TProvider>(
        KingbaseStoreType? explicitSpec,
        in RelationalTypeMappingInfo info,
        string storeBase,
        DbType dbType,
        Expression<Func<TModel, TProvider>> toProvider,
        Expression<Func<TProvider, TModel>> fromProvider)
    {
        RequireStore(explicitSpec, storeBase, typeof(TModel));
        RequireNoFacets(info, storeBase);
        var mapping = CreateMapping(typeof(TProvider), new KingbaseStoreType(storeBase, storeBase), dbType);
        var converter = new ValueConverter<TModel, TProvider>(toProvider, fromProvider);
        return (RelationalTypeMapping)mapping.WithComposedConverter(converter);
    }

    private RelationalTypeMapping CreateUlong(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        if (explicitSpec is { } spec && spec.Base == "numeric")
        {
            if (spec.Precision != 20 || spec.Scale != 0)
            {
                throw new NotSupportedException("The ulong mapping requires numeric(20,0).");
            }
        }
        else if (explicitSpec is not null)
        {
            throw new NotSupportedException("The ulong mapping requires numeric(20,0).");
        }

        if (info.Size is not null || info.Scale is not null || info.IsFixedLength == true || info.IsUnicode == true)
        {
            throw new NotSupportedException("The ulong mapping does not support size, scale, fixed-length or Unicode facets.");
        }

        var numeric = new KingbaseStoreType("numeric", "numeric(20,0)", Precision: 20, Scale: 0);
        var mapping = CreateMapping(typeof(decimal), numeric, DbType.Decimal, precision: 20, scale: 0);
        var converter = new ValueConverter<ulong, decimal>(
            value => (decimal)value,
            value => checked((ulong)value));
        return (RelationalTypeMapping)mapping.WithComposedConverter(converter);
    }

    private RelationalTypeMapping CreateDecimal(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "numeric", typeof(decimal));
        if (info.Size is not null || info.IsFixedLength == true || info.IsUnicode == true)
        {
            throw new NotSupportedException("The decimal mapping does not support text size, fixed-length or Unicode facets.");
        }

        var spec = explicitSpec ?? new KingbaseStoreType("numeric", "numeric");
        var precision = spec.Precision ?? info.Precision;
        var scale = spec.Precision is not null ? spec.Scale : info.Scale;
        if (precision is null && scale is null
            && _mode is KingbaseCompatibilityMode.MySql or KingbaseCompatibilityMode.SqlServer)
        {
            precision = 38;
            scale = 18;
        }

        if (spec.Precision is not null && info.Precision is not null && spec.Precision != info.Precision)
        {
            throw new NotSupportedException("The explicit numeric precision conflicts with the configured precision.");
        }

        if (precision is not null && precision is < 1 or > 38)
        {
            throw new ArgumentOutOfRangeException(nameof(info), "Numeric precision must be between 1 and 38.");
        }

        if (precision is null && scale is not null)
        {
            precision = 38;
        }

        if (precision is not null)
        {
            scale ??= 0;
            if (scale < 0 || scale > precision)
            {
                throw new ArgumentOutOfRangeException(nameof(info), "Numeric scale must be between 0 and the precision.");
            }
        }

        var declaration = precision is null
            ? "numeric"
            : scale is null || scale == 0 && !spec.StoreType.Contains(',', StringComparison.Ordinal)
                ? $"numeric({precision})"
                : $"numeric({precision},{scale})";
        return CreateMapping(typeof(decimal), new KingbaseStoreType("numeric", declaration, Precision: precision, Scale: scale), DbType.Decimal, precision: precision, scale: scale);
    }

    private RelationalTypeMapping CreateFloating(
        KingbaseStoreType? explicitSpec,
        in RelationalTypeMappingInfo info,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        DbType dbType,
        string storeBase)
    {
        RequireStore(explicitSpec, storeBase, clrType);
        RequireNoFacets(info, storeBase);
        var storeType = clrType == typeof(float) && _mode == KingbaseCompatibilityMode.MySql
            ? "float4"
            : storeBase;
        return CreateMapping(clrType, new KingbaseStoreType(storeBase, storeType), dbType);
    }

    private RelationalTypeMapping CreateString(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        if (explicitSpec is { } spec)
        {
            if (spec.Base is not ("text" or "character varying" or "character"))
            {
                throw new NotSupportedException($"The store type '{spec.StoreType}' is not supported for string in P0.");
            }

            if (info.Precision is not null || info.Scale is not null)
            {
                throw new NotSupportedException("Text mappings do not support precision or scale.");
            }

            if (spec.Base == "text" && (info.Size is not null || info.IsFixedLength == true))
            {
                throw new NotSupportedException("The text store type cannot enforce a length or fixed-length facet.");
            }

            if (spec.Base == "character varying" && info.IsFixedLength == true)
            {
                throw new NotSupportedException("character varying cannot be configured as fixed length.");
            }

            if (spec.Base == "character" && info.IsFixedLength == false)
            {
                throw new NotSupportedException("character(n) cannot be configured as variable length.");
            }

            var size = spec.Size ?? info.Size;
            if (size is not null && size < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(info), "Text length must be at least 1.");
            }

            if (spec.Base == "character")
            {
                if (size is null)
                {
                    throw new NotSupportedException("Fixed-length text requires an explicit length.");
                }

                return CreateMapping(
                    typeof(string),
                    new KingbaseStoreType("character", $"character({size})", Size: size, FixedLength: true),
                    DbType.StringFixedLength,
                    size: size,
                    fixedLength: true,
                    unicode: true);
            }

            if (size is not null)
            {
                return CreateMapping(
                    typeof(string),
                    new KingbaseStoreType("character varying", $"character varying({size})", Size: size),
                    DbType.String,
                    size: size,
                    unicode: true);
            }

            return CreateMapping(typeof(string), new KingbaseStoreType("text", "text"), DbType.String, unicode: true);
        }

        var configuredSize = info.Size;
        if (info.IsFixedLength == true)
        {
            if (configuredSize is null)
            {
                throw new NotSupportedException("Fixed-length text requires a configured length.");
            }

            if (configuredSize < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(info), "Text length must be at least 1.");
            }

            return CreateMapping(
                typeof(string),
                new KingbaseStoreType("character", $"character({configuredSize})", Size: configuredSize, FixedLength: true),
                DbType.StringFixedLength,
                size: configuredSize,
                fixedLength: true,
                unicode: true);
        }

        if (configuredSize is not null)
        {
            if (configuredSize < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(info), "Text length must be at least 1.");
            }

            if (info.Precision is not null || info.Scale is not null)
            {
                throw new NotSupportedException("Text mappings do not support precision or scale.");
            }

            return CreateMapping(
                typeof(string),
                new KingbaseStoreType("character varying", $"character varying({configuredSize})", Size: configuredSize),
                DbType.String,
                size: configuredSize,
                unicode: true);
        }

        if (info.Precision is not null || info.Scale is not null)
        {
            throw new NotSupportedException("Text mappings do not support precision or scale.");
        }

        return CreateMapping(typeof(string), new KingbaseStoreType("text", "text"), DbType.String, unicode: true);
    }

    private RelationalTypeMapping CreateBinary(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "bytea", typeof(byte[]));
        if (info.Size is not null || info.IsFixedLength == true || info.Precision is not null || info.Scale is not null)
        {
            throw new NotSupportedException("bytea cannot enforce length, fixed-length, precision or scale facets in P0.");
        }

        return CreateMapping(typeof(byte[]), new KingbaseStoreType("bytea", "bytea"), DbType.Binary);
    }

    private RelationalTypeMapping CreateGuid(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "uuid", typeof(Guid));
        RequireNoFacets(info, "uuid");
        return CreateMapping(typeof(Guid), new KingbaseStoreType("uuid", "uuid"), DbType.Guid);
    }

    private RelationalTypeMapping CreateDateOnly(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "date", typeof(DateOnly));
        RequireNoFacets(info, "date");
        if (_mode == KingbaseCompatibilityMode.Oracle)
        {
            var oracleMapping = CreateMapping(typeof(DateTime), new KingbaseStoreType("date", "date"), DbType.Date);
            return (RelationalTypeMapping)oracleMapping.WithComposedConverter(
                new ValueConverter<DateOnly, DateTime>(
                    value => value.ToDateTime(TimeOnly.MinValue),
                    value => DateOnly.FromDateTime(value)));
        }

        return CreateMapping(typeof(DateOnly), new KingbaseStoreType("date", "date"), DbType.Date);
    }

    private RelationalTypeMapping CreateTimeOnly(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        if (explicitSpec is { } spec && spec.Base != "time without time zone")
        {
            throw new NotSupportedException($"The store type '{spec.StoreType}' is not supported for TimeOnly in P0.");
        }

        if (info.Size is not null || info.Scale is not null || info.IsFixedLength == true || info.IsUnicode == true)
        {
            throw new NotSupportedException("TimeOnly does not support size, scale, fixed-length or Unicode facets.");
        }

        var precision = explicitSpec?.Precision ?? info.Precision;
        if (explicitSpec?.Precision is not null && info.Precision is not null && explicitSpec.Value.Precision != info.Precision)
        {
            throw new NotSupportedException("The explicit temporal precision conflicts with the configured precision.");
        }

        KingbaseStoreType.ValidateTemporalPrecision(precision, nameof(info));
        var store = new KingbaseStoreType(
            "time without time zone",
            precision is null && _mode == KingbaseCompatibilityMode.MySql
                ? "time(6) without time zone"
                : precision is null ? "time without time zone" : $"time({precision}) without time zone",
            Precision: precision);
        return CreateMapping(typeof(TimeOnly), store, DbType.Time, precision: precision);
    }

    private RelationalTypeMapping CreateDateTime(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        if (explicitSpec is { } spec
            && spec.Base != "timestamp without time zone"
            && !(_mode == KingbaseCompatibilityMode.SqlServer && spec.Base == "datetime2"))
        {
            throw new NotSupportedException($"The store type '{spec.StoreType}' is not supported for DateTime in P0.");
        }

        if (info.Size is not null || info.Scale is not null || info.IsFixedLength == true || info.IsUnicode == true)
        {
            throw new NotSupportedException("DateTime does not support size, scale, fixed-length or Unicode facets.");
        }

        var precision = explicitSpec?.Precision ?? info.Precision;
        if (explicitSpec?.Precision is not null && info.Precision is not null && explicitSpec.Value.Precision != info.Precision)
        {
            throw new NotSupportedException("The explicit temporal precision conflicts with the configured precision.");
        }

        KingbaseStoreType.ValidateTemporalPrecision(precision, nameof(info));
        var store = new KingbaseStoreType(
            "timestamp without time zone",
            _mode == KingbaseCompatibilityMode.SqlServer
                ? precision is null ? "datetime2" : $"datetime2({precision})"
                : precision is null && _mode == KingbaseCompatibilityMode.MySql
                    ? "timestamp(6) without time zone"
                    : precision is null ? "timestamp without time zone" : $"timestamp({precision}) without time zone",
            Precision: precision);
        return CreateMapping(typeof(DateTime), store, DbType.DateTime2, precision: precision);
    }

    private RelationalTypeMapping CreateDateTimeOffset(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        if (explicitSpec is { } spec
            && spec.Base != "timestamp with time zone"
            && !(_mode == KingbaseCompatibilityMode.MySql && spec.Base == "timestamp without time zone"))
        {
            throw new NotSupportedException($"The store type '{spec.StoreType}' is not supported for DateTimeOffset in P0.");
        }

        if (info.Size is not null || info.Scale is not null || info.IsFixedLength == true || info.IsUnicode == true)
        {
            throw new NotSupportedException("DateTimeOffset does not support size, scale, fixed-length or Unicode facets.");
        }

        var precision = explicitSpec?.Precision ?? info.Precision;
        if (explicitSpec?.Precision is not null && info.Precision is not null && explicitSpec.Value.Precision != info.Precision)
        {
            throw new NotSupportedException("The explicit temporal precision conflicts with the configured precision.");
        }

        KingbaseStoreType.ValidateTemporalPrecision(precision, nameof(info));
        if (_mode == KingbaseCompatibilityMode.MySql)
        {
            if (explicitSpec is { } mysqlSpec
                && mysqlSpec.Base is not ("timestamp with time zone" or "timestamp without time zone"))
            {
                throw new NotSupportedException($"The store type '{mysqlSpec.StoreType}' is not supported for DateTimeOffset in MySQL mode.");
            }

            var mysqlStore = new KingbaseStoreType(
                "timestamp without time zone",
                precision is null ? "timestamp(6) without time zone" : $"timestamp({precision}) without time zone",
                Precision: precision);
            var mysqlMapping = CreateMapping(typeof(DateTime), mysqlStore, DbType.DateTime2, precision: precision);
            return (RelationalTypeMapping)mysqlMapping.WithComposedConverter(
                new ValueConverter<DateTimeOffset, DateTime>(
                    value => DateTime.SpecifyKind(value.UtcDateTime, DateTimeKind.Unspecified),
                    value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc))));
        }

        var store = new KingbaseStoreType(
            "timestamp with time zone",
            precision is null ? "timestamp with time zone" : $"timestamp({precision}) with time zone",
            Precision: precision);
        return CreateMapping(typeof(DateTimeOffset), store, DbType.DateTimeOffset, precision: precision);
    }

    private RelationalTypeMapping CreateTimeSpan(KingbaseStoreType? explicitSpec, in RelationalTypeMappingInfo info)
    {
        RequireStore(explicitSpec, "interval", typeof(TimeSpan));
        if (info.Size is not null || info.Scale is not null || info.IsFixedLength == true || info.IsUnicode == true)
        {
            throw new NotSupportedException("TimeSpan does not support size, scale, fixed-length or Unicode facets.");
        }

        var precision = explicitSpec?.Precision ?? info.Precision;
        if (explicitSpec?.Precision is not null && info.Precision is not null && explicitSpec.Value.Precision != info.Precision)
        {
            throw new NotSupportedException("The explicit temporal precision conflicts with the configured precision.");
        }

        KingbaseStoreType.ValidateTemporalPrecision(precision, nameof(info));
        var store = new KingbaseStoreType(
            "interval",
            precision is null ? "interval" : $"interval({precision})",
            Precision: precision);
        return CreateMapping(typeof(TimeSpan), store, DbType.Object, precision: precision);
    }

    private RelationalTypeMapping CreateMapping(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        Type clrType,
        KingbaseStoreType spec,
        DbType dbType,
        int? size = null,
        int? precision = null,
        int? scale = null,
        bool fixedLength = false,
        bool unicode = false)
    {
        return KingbaseTypeMapping.Create(
            _mode,
            clrType,
            spec,
            dbType,
            size,
            precision,
            scale,
            fixedLength,
            unicode);
    }
}
