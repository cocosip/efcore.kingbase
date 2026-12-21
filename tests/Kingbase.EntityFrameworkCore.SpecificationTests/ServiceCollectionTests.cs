using Kingbase.EntityFrameworkCore;
using Kingbase.EntityFrameworkCore.TestUtilities;
using Microsoft.EntityFrameworkCore;

namespace Kingbase.EntityFrameworkCore.SpecificationTests;

public abstract class KingbaseServiceCollectionTests(KingbaseCompatibilityMode mode)
    : RelationalServiceCollectionExtensionsTestBase(new KingbaseSpecTestHelpers(mode));

public sealed class PostgreSqlServiceCollectionTests()
    : KingbaseServiceCollectionTests(KingbaseCompatibilityMode.PostgreSql);

public sealed class OracleServiceCollectionTests()
    : KingbaseServiceCollectionTests(KingbaseCompatibilityMode.Oracle);

public sealed class MySqlServiceCollectionTests()
    : KingbaseServiceCollectionTests(KingbaseCompatibilityMode.MySql);

public sealed class SqlServerServiceCollectionTests()
    : KingbaseServiceCollectionTests(KingbaseCompatibilityMode.SqlServer);
