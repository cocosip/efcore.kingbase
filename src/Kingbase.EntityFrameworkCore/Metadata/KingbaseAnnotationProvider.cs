using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Kingbase.EntityFrameworkCore.Metadata;

internal sealed class KingbaseAnnotationProvider : RelationalAnnotationProvider
{
    public KingbaseAnnotationProvider(RelationalAnnotationProviderDependencies dependencies)
        : base(dependencies)
    {
    }

    public override IEnumerable<IAnnotation> For(ITable table, bool designTime)
    {
        if (!designTime)
        {
            yield break;
        }

        var entityType = table.EntityTypeMappings.FirstOrDefault()?.TypeBase as IEntityType;
        if (entityType?.GetComment() is { } comment)
        {
            yield return new Annotation(RelationalAnnotationNames.Comment, comment);
        }
    }

    public override IEnumerable<IAnnotation> For(IColumn column, bool designTime)
    {
        if (!designTime)
        {
            yield break;
        }

        var properties = column.PropertyMappings.Select(mapping => mapping.Property).ToList();
        if (properties.Count == 0)
        {
            yield break;
        }

        if (properties.Select(property => property.GetComment()).FirstOrDefault(comment => comment is not null) is { } columnComment)
        {
            yield return new Annotation(RelationalAnnotationNames.Comment, columnComment);
        }

        // Entity-splitting fragment tables receive the shared key as a non-generated FK column;
        // only the principal table owns the identity/default generation annotation.
        var isSplitFragment = column.Table.EntityTypeMappings.Any(
            mapping => mapping.IsSplitEntityTypePrincipal == false
                && mapping.TypeBase is IEntityType entityType
                && !entityType.IsOwned());
        if (!isSplitFragment
            && properties
                .Select(property => property.GetValueGenerationStrategy())
                .FirstOrDefault(strategy => strategy is not null) is { } strategy
            && strategy != KingbaseValueGenerationStrategy.None)
        {
            yield return new Annotation(KingbaseAnnotationNames.ValueGenerationStrategy, strategy);
        }
    }
}
