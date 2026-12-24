using System.Data;
using System.IO;
using System.Text;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kingbase.EntityFrameworkCore;

/// <summary>
///     Provider-owned transaction, connection and cancellation contracts for KingbaseConnector bulk paths.
///     COPY commands are caller-supplied raw SQL escape hatches; the provider does not parse or scope-check them.
/// </summary>
public static class KingbaseBulkExtensions
{
    /// <summary>
    ///     Streams rows through KingbaseConnector binary COPY using the EF context's connection and transaction.
    ///     The context connection is opened for the operation when necessary and returned to its prior state;
    ///     caller-owned transactions are neither committed nor rolled back.
    /// </summary>
    public static async Task<ulong> KingbaseCopyImportAsync(
        this DbContext context,
        string copyCommand,
        IReadOnlyList<KingbaseDbType> columnTypes,
        IEnumerable<object?[]> rows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(copyCommand);
        ArgumentNullException.ThrowIfNull(columnTypes);
        ArgumentNullException.ThrowIfNull(rows);
        if (columnTypes.Count == 0)
        {
            throw new ArgumentException("At least one COPY column type is required.", nameof(columnTypes));
        }

        await using var connection = await KingbaseConnectionLease.OpenAsync(context, cancellationToken);
        KingbaseBinaryImporter? importer = null;
        try
        {
            importer = await connection.Driver.BeginBinaryImportAsync(copyCommand, columnTypes, cancellationToken);
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (row is null || row.Length != columnTypes.Count)
                {
                    throw new ArgumentException(
                        $"Each COPY row must contain exactly {columnTypes.Count} values.",
                        nameof(rows));
                }

                await importer.WriteRowAsync(row, cancellationToken);
            }

            return await importer.CompleteAsync(cancellationToken);
        }
        catch
        {
            if (importer is not null)
            {
                try
                {
                    await importer.CancelAsync();
                }
                catch
                {
                    // Preserve the primary cancellation/COPY failure.
                }
            }

            throw;
        }
        finally
        {
            if (importer is not null)
            {
                await importer.DisposeAsync();
            }
        }
    }

    /// <summary>
    ///     Reads all rows through KingbaseConnector binary COPY using the EF context's connection and transaction.
    ///     The context connection is opened for the operation when necessary and returned to its prior state.
    /// </summary>
    public static async Task<IReadOnlyList<object?[]>> KingbaseCopyExportAsync(
        this DbContext context,
        string copyCommand,
        IReadOnlyList<KingbaseDbType> columnTypes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(copyCommand);
        ArgumentNullException.ThrowIfNull(columnTypes);
        if (columnTypes.Count == 0)
        {
            throw new ArgumentException("At least one COPY column type is required.", nameof(columnTypes));
        }

        await using var connection = await KingbaseConnectionLease.OpenAsync(context, cancellationToken);
        await using var exporter = await connection.Driver.BeginBinaryExportAsync(copyCommand, columnTypes, cancellationToken);
        var rows = new List<object?[]>();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = await exporter.ReadRowAsync(cancellationToken);
            if (row is null)
            {
                return rows;
            }

            rows.Add(row);
        }
    }

    /// <summary>
    ///     Streams text COPY rows using the EF context's connection and transaction.
    /// </summary>
    public static async Task<ulong> KingbaseTextCopyImportAsync(
        this DbContext context,
        string copyCommand,
        string text,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(copyCommand);
        ArgumentNullException.ThrowIfNull(text);

        await using var connection = await KingbaseConnectionLease.OpenAsync(context, cancellationToken);
        KingbaseTextCopyWriter? writer = null;
        try
        {
            writer = await connection.Driver.BeginTextImportAsync(copyCommand, cancellationToken);
            await writer.WriteAsync(text.AsMemory(), cancellationToken);
            return await writer.CompleteAsync();
        }
        catch
        {
            if (writer is not null)
            {
                try
                {
                    await writer.CancelAsync();
                }
                catch
                {
                    // Preserve the primary cancellation/COPY failure.
                }
            }

            throw;
        }
        finally
        {
            if (writer is not null)
            {
                await writer.DisposeAsync();
            }
        }
    }

    /// <summary>
    ///     Reads text COPY output using the EF context's connection and transaction.
    /// </summary>
    public static async Task<string> KingbaseTextCopyExportAsync(
        this DbContext context,
        string copyCommand,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(copyCommand);

        await using var connection = await KingbaseConnectionLease.OpenAsync(context, cancellationToken);
        using var reader = await connection.Driver.BeginTextExportAsync(copyCommand, cancellationToken);
        var builder = new StringBuilder();
        var buffer = new char[4096];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0)
            {
                return builder.ToString();
            }

            builder.Append(buffer, 0, read);
        }
    }

    /// <summary>
    ///     Creates a server large object on the EF context's connection/transaction and returns its OID.
    /// </summary>
    public static async Task<uint> CreateKingbaseLargeObjectAsync(
        this DbContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        RequireLocalTransaction(context);
        await using var connection = await KingbaseConnectionLease.OpenAsync(context, cancellationToken);
        return await new KingbaseLargeObjectManager(connection.Driver).CreateAsync(0, cancellationToken);
    }

    /// <summary>
    ///     Opens a provider-owned LOB streaming lease; dispose the lease before ending the transaction
    ///     and before reusing the DbContext. The lease keeps the EF connection open until disposal.
    /// </summary>
    public static async Task<KingbaseLargeObjectLease> OpenKingbaseLargeObjectAsync(
        this DbContext context,
        uint oid,
        FileAccess access = FileAccess.ReadWrite,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (oid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(oid), "A large object OID must be non-zero.");
        }

        RequireLocalTransaction(context);
        var connection = await KingbaseConnectionLease.OpenAsync(context, cancellationToken);
        try
        {
            var stream = await new KingbaseLargeObjectManager(connection.Driver).OpenAsync(oid, access, cancellationToken);
            return new KingbaseLargeObjectLease(stream, connection);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    ///     Unlinks (deletes) a server large object on the EF context's connection/transaction.
    /// </summary>
    public static async Task UnlinkKingbaseLargeObjectAsync(
        this DbContext context,
        uint oid,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (oid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(oid), "A large object OID must be non-zero.");
        }

        RequireLocalTransaction(context);
        await using var connection = await KingbaseConnectionLease.OpenAsync(context, cancellationToken);
        await new KingbaseLargeObjectManager(connection.Driver).UnlinkAsync(oid, cancellationToken);
    }

    private static void RequireLocalTransaction(DbContext context)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Kingbase large object operations require an explicit local EF transaction; "
                + "start a transaction and keep it active until the lease is disposed.");
        }
    }
}

/// <summary>
///     A LOB stream lease that owns the driver stream and returns an EF-opened connection to its prior state on disposal.
///     Caller-owned connections and caller-owned transactions are not committed, rolled back or disposed.
/// </summary>
public sealed class KingbaseLargeObjectLease : IAsyncDisposable, IDisposable
{
    private readonly KingbaseLargeObjectStream _stream;
    private readonly KingbaseConnectionLease _connection;
    private int _disposed;

    internal KingbaseLargeObjectLease(KingbaseLargeObjectStream stream, KingbaseConnectionLease connection)
    {
        _stream = stream;
        _connection = connection;
    }

    /// <summary>The driver large-object stream; valid only until this lease is disposed.</summary>
    public Stream Stream => _stream;

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            _stream.Dispose();
        }
        finally
        {
            _connection.Dispose();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            await _stream.DisposeAsync();
        }
        finally
        {
            await _connection.DisposeAsync();
        }
    }
}

internal sealed class KingbaseConnectionLease : IDisposable, IAsyncDisposable
{
    private readonly IRelationalConnection _connection;
    private readonly bool _openedByLease;
    private int _disposed;

    private KingbaseConnectionLease(
        IRelationalConnection connection,
        KingbaseConnection driver,
        bool openedByLease)
    {
        _connection = connection;
        Driver = driver;
        _openedByLease = openedByLease;
    }

    public KingbaseConnection Driver { get; }

    public static async Task<KingbaseConnectionLease> OpenAsync(DbContext context, CancellationToken cancellationToken)
    {
        var connection = context.GetService<IRelationalConnection>();
        if (connection.DbConnection is not KingbaseConnection driver)
        {
            throw new InvalidOperationException(
                "Kingbase bulk and LOB operations require a KingbaseConnector.KingbaseConnection supplied by the provider.");
        }

        var openedByLease = driver.State != ConnectionState.Open;
        if (openedByLease)
        {
            await connection.OpenAsync(cancellationToken);
        }

        return new KingbaseConnectionLease(connection, driver, openedByLease);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0 || !_openedByLease)
        {
            return;
        }

        _connection.Close();
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0 || !_openedByLease)
        {
            return;
        }

        await _connection.CloseAsync();
    }
}
