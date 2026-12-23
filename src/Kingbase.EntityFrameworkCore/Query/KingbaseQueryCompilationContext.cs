using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.Internal;

namespace Kingbase.EntityFrameworkCore.Query;

#pragma warning disable EF1001 // Required EF Core 10 extension point for provider buffering; remove when EF exposes a public factory hook.
#pragma warning disable EF9100 // Precompiled queries are an explicitly promoted EF Core 10 provider feature.
internal sealed class KingbaseQueryCompilationContext : RelationalQueryCompilationContext
{
    public KingbaseQueryCompilationContext(
        QueryCompilationContextDependencies dependencies,
        RelationalQueryCompilationContextDependencies relationalDependencies,
        bool async)
        : base(dependencies, relationalDependencies, async)
    {
    }

    public KingbaseQueryCompilationContext(
        QueryCompilationContextDependencies dependencies,
        RelationalQueryCompilationContextDependencies relationalDependencies,
        bool async,
        bool precompiling,
        IReadOnlySet<string> nonNullableReferenceTypeParameters)
        : base(
            dependencies,
            relationalDependencies,
            async,
            precompiling,
            nonNullableReferenceTypeParameters)
    {
    }

    public override bool IsBuffering => true;

    public override bool SupportsPrecompiledQuery => true;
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

    public override QueryCompilationContext CreatePrecompiled(
        bool async,
        IReadOnlySet<string> nonNullableReferenceTypeParameters)
        => new KingbaseQueryCompilationContext(
            _dependencies,
            _relationalDependencies,
            async,
            precompiling: true,
            nonNullableReferenceTypeParameters);
}
#pragma warning restore EF9100
#pragma warning restore EF1001
