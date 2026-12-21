using Microsoft.EntityFrameworkCore.Update;

namespace Kingbase.EntityFrameworkCore.Update;

internal sealed class KingbaseUpdateSqlGenerator : UpdateSqlGenerator
{
    public KingbaseUpdateSqlGenerator(UpdateSqlGeneratorDependencies dependencies)
        : base(dependencies)
    {
    }
}
