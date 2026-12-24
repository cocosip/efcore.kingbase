using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Microsoft.EntityFrameworkCore;

/// <summary>
///     Explicit native-type mappings for advanced reverse-engineered / pre-provisioned database types.
///     The provider emits the column type but does not create or drop enum, composite or domain types.
/// </summary>
public static class KingbaseNativeTypeExtensions
{
    private static readonly Regex SimpleTypeName = new(
        @"\A[A-Za-z_][A-Za-z0-9_$]*\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    ///     Maps a property to a pre-provisioned native enum type. The CLR enum must also be registered
    ///     on the KingbaseConnector data source's <c>TypeMappings</c> registry using the same
    ///     schema-qualified server type name.
    /// </summary>
    public static PropertyBuilder<TEnum> UseKingbaseEnum<TEnum>(
        this PropertyBuilder<TEnum> propertyBuilder,
        string enumName,
        string? schema = null)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(propertyBuilder);
        return propertyBuilder.HasColumnType(NativeTypeName(enumName, schema));
    }

    /// <summary>Nullable counterpart of the enum mapping method.</summary>
    public static PropertyBuilder<TEnum?> UseKingbaseEnum<TEnum>(
        this PropertyBuilder<TEnum?> propertyBuilder,
        string enumName,
        string? schema = null)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(propertyBuilder);
        return propertyBuilder.HasColumnType(NativeTypeName(enumName, schema));
    }

    /// <summary>
    ///     Maps a property to a pre-provisioned composite type. Register the CLR type on the
    ///     KingbaseConnector data source's <c>TypeMappings</c> registry with the same
    ///     schema-qualified server type name.
    /// </summary>
    public static PropertyBuilder<T> UseKingbaseComposite<T>(
        this PropertyBuilder<T> propertyBuilder,
        string compositeName,
        string? schema = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(propertyBuilder);
        return propertyBuilder.HasColumnType(NativeTypeName(compositeName, schema));
    }

    /// <summary>
    ///     Maps a property to a pre-provisioned domain using the baseline mapping of the property's
    ///     CLR type for parameters, reading and query operators.
    /// </summary>
    public static PropertyBuilder<TProperty> UseKingbaseDomain<TProperty>(
        this PropertyBuilder<TProperty> propertyBuilder,
        string domainName,
        string? schema = null)
    {
        ArgumentNullException.ThrowIfNull(propertyBuilder);
        return propertyBuilder.HasColumnType(NativeTypeName(domainName, schema));
    }

    private static string NativeTypeName(string name, string? schema)
    {
        ValidateIdentifier(name, nameof(name));
        if (schema is not null)
        {
            ValidateIdentifier(schema, nameof(schema));
        }

        return schema is null
            ? $"\"{name}\""
            : $"\"{schema}\".\"{name}\"";
    }

    private static void ValidateIdentifier(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        if (!SimpleTypeName.IsMatch(value))
        {
            throw new ArgumentException(
                "Native enum, composite and domain names must be simple SQL identifiers.",
                parameterName);
        }
    }
}
