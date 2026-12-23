using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.Internal;

namespace Kingbase.EntityFrameworkCore.Query;

#pragma warning disable EF1001 // Required EF Core 10 extension point for provider buffering; remove when EF exposes a public factory hook.
internal sealed class KingbaseQueryCompilationContext : RelationalQueryCompilationContext
{
    public KingbaseQueryCompilationContext(
        QueryCompilationContextDependencies dependencies,
        RelationalQueryCompilationContextDependencies relationalDependencies,
        bool async)
        : base(dependencies, relationalDependencies, async)
    {
    }

    public override bool IsBuffering => true;
}

internal sealed class KingbaseQueryCompilationContextFactory : RelationalQueryCompilationContextFactory
{
    private readonly QueryCompilationContextDependencies _dependencies;
    private readonly RelationalQueryCompilationContextDependencies _relationalDependencies;

    public KingbaseQueryCompilationContextFactory(
        QueryCompilationContextDependencies dependencies,
        RelationalQueryCompilationContextDependencies relationalDependencies)
        : base(dependencies, relationalDependencies)
    {
        _dependencies = dependencies;
        _relationalDependencies = relationalDependencies;
    }

    public override QueryCompilationContext Create(bool async)
        => new KingbaseQueryCompilationContext(_dependencies, _relationalDependencies, async);

}
#pragma warning restore EF1001
