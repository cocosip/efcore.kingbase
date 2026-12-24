using Kingbase.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Microsoft.EntityFrameworkCore;

/// <summary>
///     Provider-specific HiLo key configuration for Kingbase sequences.
/// </summary>
public static class KingbaseHiLoExtensions
{
    /// <summary>
    ///     Configures a property to use a database sequence with HiLo block allocation.
    ///     The sequence is created by the provider's migrations/DDL in the configured schema.
    /// </summary>
    public static PropertyBuilder UseKingbaseHiLo(
        this PropertyBuilder propertyBuilder,
        string? sequenceName = null,
        int blockSize = 10)
    {
        ArgumentNullException.ThrowIfNull(propertyBuilder);
        var property = propertyBuilder.Metadata;
        var clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (clrType != typeof(sbyte)
            && clrType != typeof(byte)
            && clrType != typeof(short)
            && clrType != typeof(ushort)
            && clrType != typeof(int)
            && clrType != typeof(uint)
            && clrType != typeof(long))
        {
            throw new NotSupportedException(
                $"Kingbase HiLo supports sbyte, byte, short, ushort, int, uint and long keys, not '{property.ClrType.Name}'.");
        }

        if (blockSize is < 1 or > 1_000_000)
        {
            throw new ArgumentOutOfRangeException(nameof(blockSize), "HiLo block size must be between 1 and 1,000,000.");
        }

        var name = string.IsNullOrWhiteSpace(sequenceName)
            ? property.DeclaringType.ShortName() + "HiLo"
            : sequenceName;
        if (name.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Sequence names cannot contain NUL characters.", nameof(sequenceName));
        }

        property.SetAnnotation(KingbaseAnnotationNames.ValueGenerationStrategy, null);
        propertyBuilder.HasAnnotation(KingbaseAnnotationNames.HiLoSequenceName, name);
        propertyBuilder.HasAnnotation(KingbaseAnnotationNames.HiLoSequenceBlockSize, blockSize);
        propertyBuilder.ValueGeneratedOnAdd();
        return propertyBuilder;
    }

    /// <summary>
    ///     Configures a property to use a database sequence with HiLo block allocation.
    /// </summary>
    public static PropertyBuilder<TProperty> UseKingbaseHiLo<TProperty>(
        this PropertyBuilder<TProperty> propertyBuilder,
        string? sequenceName = null,
        int blockSize = 10)
    {
        UseKingbaseHiLo((PropertyBuilder)propertyBuilder, sequenceName, blockSize);
        return propertyBuilder;
    }
}
