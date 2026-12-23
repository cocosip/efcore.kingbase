using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Kingbase.EntityFrameworkCore.Metadata.Conventions;

internal sealed class KingbaseHiLoConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var property in modelBuilder.Metadata.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
        {
            if (property.FindAnnotation(KingbaseAnnotationNames.HiLoSequenceName)?.Value is not string sequenceName)
            {
                continue;
            }

            var schema = property.FindAnnotation(KingbaseAnnotationNames.HiLoSequenceSchema)?.Value as string;
            modelBuilder.HasSequence(sequenceName, schema, fromDataAnnotation: false)?
                .IncrementsBy(1, fromDataAnnotation: false)?
                .StartsAt(1, fromDataAnnotation: false);
        }
    }
}
