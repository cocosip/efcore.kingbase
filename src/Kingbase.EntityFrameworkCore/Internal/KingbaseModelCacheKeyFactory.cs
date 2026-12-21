using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Kingbase.EntityFrameworkCore.Internal;

internal sealed class KingbaseModelCacheKeyFactory : ModelCacheKeyFactory
{
    private readonly KingbaseCompatibilityMode _compatibilityMode;

    public KingbaseModelCacheKeyFactory(
        ModelCacheKeyFactoryDependencies dependencies,
        KingbaseCompatibilityMode compatibilityMode)
        : base(dependencies)
    {
        _compatibilityMode = compatibilityMode;
    }

    public override object Create(DbContext context, bool designTime)
        => new KingbaseModelCacheKey(base.Create(context, designTime), _compatibilityMode);

    private readonly record struct KingbaseModelCacheKey(
        object BaseKey,
        KingbaseCompatibilityMode CompatibilityMode);
}
