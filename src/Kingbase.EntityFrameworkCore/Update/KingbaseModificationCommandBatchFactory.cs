using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.Update;

internal sealed class KingbaseModificationCommandBatchFactory : IModificationCommandBatchFactory
{
    private readonly ModificationCommandBatchFactoryDependencies _dependencies;

    public KingbaseModificationCommandBatchFactory(ModificationCommandBatchFactoryDependencies dependencies)
        => _dependencies = dependencies;

    public ModificationCommandBatch Create()
    {
        var maxBatchSize = _dependencies.CurrentContext.Context
            .GetService<IDbContextOptions>()
            .Extensions.OfType<RelationalOptionsExtension>()
            .Select(extension => extension.MaxBatchSize)
            .FirstOrDefault(value => value is not null) ?? 1;
        return new KingbaseModificationCommandBatch(_dependencies, maxBatchSize);
    }
}
