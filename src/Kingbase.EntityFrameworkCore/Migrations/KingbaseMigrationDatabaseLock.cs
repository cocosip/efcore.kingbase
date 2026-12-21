using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore.Migrations;

internal sealed class KingbaseMigrationDatabaseLock : IMigrationsDatabaseLock
{
    private readonly IRelationalCommand _releaseCommand;
    private readonly RelationalCommandParameterObject _parameters;
    private readonly IHistoryRepository _historyRepository;
    private bool _disposed;

    public KingbaseMigrationDatabaseLock(
        IRelationalCommand releaseCommand,
        RelationalCommandParameterObject parameters,
        IHistoryRepository historyRepository)
    {
        _releaseCommand = releaseCommand;
        _parameters = parameters;
        _historyRepository = historyRepository;
    }

    public IHistoryRepository HistoryRepository => _historyRepository;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _releaseCommand.ExecuteScalar(_parameters);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _releaseCommand.ExecuteScalarAsync(_parameters).ConfigureAwait(false);
    }
}
