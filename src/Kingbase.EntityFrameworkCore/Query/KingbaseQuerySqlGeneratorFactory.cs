using Microsoft.EntityFrameworkCore.Query;

namespace Kingbase.EntityFrameworkCore.Query;

internal sealed class KingbaseQuerySqlGeneratorFactory : IQuerySqlGeneratorFactory
{
    private readonly QuerySqlGeneratorDependencies _dependencies;
    private readonly KingbaseCompatibilityMode _mode;

    public KingbaseQuerySqlGeneratorFactory(
        QuerySqlGeneratorDependencies dependencies,
        KingbaseCompatibilityMode mode)
    {
        _dependencies = dependencies;
        _mode = mode;
    }

    public QuerySqlGenerator Create() => new KingbaseQuerySqlGenerator(_dependencies, _mode);
}
