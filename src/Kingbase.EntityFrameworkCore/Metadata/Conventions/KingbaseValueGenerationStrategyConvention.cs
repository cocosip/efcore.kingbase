using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Kingbase.EntityFrameworkCore.Metadata.Conventions;

internal sealed class KingbaseValueGenerationStrategyConvention : IModelFinalizingConvention
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseValueGenerationStrategyConvention(KingbaseCompatibilityMode mode)
    {
        _mode = mode;
    }

    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        modelBuilder.HasAnnotation(
            KingbaseAnnotationNames.CompatibilityMode,
            _mode.ToString(),
            fromDataAnnotation: false);

        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            if (entityType.FindPrimaryKey() is not { } primaryKey)
            {
                continue;
            }

            foreach (var property in primaryKey.Properties)
            {
                if (property.GetValueGenerationStrategy() is not null
                    || property.ValueGenerated != ValueGenerated.OnAdd
                    || property.FindAnnotation(KingbaseAnnotationNames.HiLoSequenceName) is not null
                    || (property.IsForeignKey() && !entityType.GetMappingFragments().Any()))
                {
                    continue;
                }

                if (SupportsIdentity(property.ClrType))
                {
                    property.Builder.HasAnnotation(
                        KingbaseAnnotationNames.ValueGenerationStrategy,
                        KingbaseValueGenerationStrategy.IdentityByDefault,
                        fromDataAnnotation: false);
                }
            }
        }
    }

    internal static bool SupportsIdentity(Type clrType)
    {
        var type = Nullable.GetUnderlyingType(clrType) ?? clrType;
        return type == typeof(sbyte)
            || type == typeof(byte)
            || type == typeof(short)
            || type == typeof(ushort)
            || type == typeof(int)
            || type == typeof(uint)
            || type == typeof(long);
    }
}
