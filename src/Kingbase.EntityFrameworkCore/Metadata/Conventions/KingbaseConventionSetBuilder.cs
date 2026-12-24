using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;

namespace Kingbase.EntityFrameworkCore.Metadata.Conventions;

internal sealed class KingbaseConventionSetBuilder : RelationalConventionSetBuilder
{
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseConventionSetBuilder(
        ProviderConventionSetBuilderDependencies dependencies,
        RelationalConventionSetBuilderDependencies relationalDependencies,
        KingbaseCompatibilityMode mode)
        : base(dependencies, relationalDependencies)
    {
        _mode = mode;
    }

    public override ConventionSet CreateConventionSet()
    {
        var conventionSet = base.CreateConventionSet();
        conventionSet.ModelFinalizingConventions.Add(new KingbaseHiLoConvention());
        conventionSet.ModelFinalizingConventions.Add(new KingbaseValueGenerationStrategyConvention(_mode));
        return conventionSet;
    }
}
