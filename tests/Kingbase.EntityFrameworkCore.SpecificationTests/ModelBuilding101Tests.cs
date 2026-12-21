using Kingbase.EntityFrameworkCore;
using Kingbase.EntityFrameworkCore.TestUtilities;
using Microsoft.EntityFrameworkCore;

namespace Kingbase.EntityFrameworkCore.SpecificationTests;

public abstract class KingbaseModelBuilding101Tests(KingbaseCompatibilityMode mode)
    : ModelBuilding101RelationalTestBase
{
    protected override DbContextOptionsBuilder ConfigureContext(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder
            .UseKingbase(
                "Host=does-not-exist.invalid;Port=1;Database=model_building_101;Username=test;SSL Mode=Disable;Pooling=false",
                mode)
            .EnableKingbaseSchemaManagement("app")
            .AddInterceptors(KingbaseSpecTestHelpers.NoDatabaseAccess.Instance);
}

public sealed class PostgreSqlModelBuilding101Tests()
    : KingbaseModelBuilding101Tests(KingbaseCompatibilityMode.PostgreSql);

public sealed class OracleModelBuilding101Tests()
    : KingbaseModelBuilding101Tests(KingbaseCompatibilityMode.Oracle);

public sealed class MySqlModelBuilding101Tests()
    : KingbaseModelBuilding101Tests(KingbaseCompatibilityMode.MySql);

public sealed class SqlServerModelBuilding101Tests()
    : KingbaseModelBuilding101Tests(KingbaseCompatibilityMode.SqlServer);
