using Microsoft.EntityFrameworkCore.Metadata;

namespace Kingbase.EntityFrameworkCore.Metadata;

internal static class KingbasePropertyExtensions
{
    internal static KingbaseValueGenerationStrategy? GetValueGenerationStrategy(this IReadOnlyProperty property)
    {
        var value = property[KingbaseAnnotationNames.ValueGenerationStrategy];
        return value is KingbaseValueGenerationStrategy strategy ? strategy : null;
    }

    internal static KingbaseValueGenerationStrategy? GetValueGenerationStrategy(this IConventionProperty property)
    {
        var value = property[KingbaseAnnotationNames.ValueGenerationStrategy];
        return value is KingbaseValueGenerationStrategy strategy ? strategy : null;
    }
}

