using System.Data.Common;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Storage;

internal sealed class KingbaseRelationalConnection : RelationalConnection
{
    public KingbaseRelationalConnection(RelationalConnectionDependencies dependencies)
        : base(dependencies)
    {
    }

    protected override DbConnection CreateDbConnection()
        => new KingbaseConnection(
            ConnectionString
            ?? throw new InvalidOperationException("The Kingbase connection string is not configured."));
}

