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

        var property = column.PropertyMappings.Select(mapping => mapping.Property).FirstOrDefault();
        if (property is null)
        {
            yield break;
        }

        if (property.GetComment() is { } comment)
        {
            yield return new Annotation(RelationalAnnotationNames.Comment, comment);
        }

        if (property.GetValueGenerationStrategy() is { } strategy
            && strategy != KingbaseValueGenerationStrategy.None)
        {
            yield return new Annotation(KingbaseAnnotationNames.ValueGenerationStrategy, strategy);
        }
    }
}
