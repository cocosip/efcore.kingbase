using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;

namespace Kingbase.EntityFrameworkCore.Metadata.Conventions;

internal sealed class KingbaseConventionSetBuilder : RelationalConventionSetBuilder
{
    public KingbaseConventionSetBuilder(
        ProviderConventionSetBuilderDependencies dependencies,
        RelationalConventionSetBuilderDependencies relationalDependencies)
        : base(dependencies, relationalDependencies)
    {
    }

    public override ConventionSet CreateConventionSet()
    {
        var conventionSet = base.CreateConventionSet();
        conventionSet.ModelFinalizingConventions.Add(new KingbaseHiLoConvention());
        conventionSet.ModelFinalizingConventions.Add(new KingbaseValueGenerationStrategyConvention());
        return conventionSet;
    }
}
