using System.Data.Common;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

public sealed class LiveCleanupResilienceTests
{
    public static IEnumerable<object[]> Modes()
    {
        yield return [KingbaseCompatibilityMode.PostgreSql];
        yield return [KingbaseCompatibilityMode.Oracle];
        yield return [KingbaseCompatibilityMode.MySql];
        yield return [KingbaseCompatibilityMode.SqlServer];
    }

    [LiveTheory]
    [MemberData(nameof(Modes))]
    public async Task Transaction_cleanup_failure_does_not_mask_primary_error_and_context_recovers(
        KingbaseCompatibilityMode mode)
    {
        var settings = LiveTestSupport.GetSettings(mode);
        var (creator, tableName) = LiveTestSupport.CreateContext(mode);
        await using var _ = creator;
        await creator.CreateAsync();
        LoopbackTcpProxy? proxy = null;
        LiveContext? context = null;
        try
        {
            var seed = new LiveEntity
            {
                Name = "cleanup-row",
                Active = true,
                Amount = 10.00m,
                CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
                UpdatedAt = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.FromHours(8)),
                Uid = Guid.NewGuid(),
                Payload = [1, 2, 3],
                Count = 1,
                Day = new DateOnly(2024, 1, 1),
                Time = new TimeOnly(1, 1, 1),
                Duration = TimeSpan.FromSeconds(1),
                Version = 1,
                StatusNumeric = LiveStatus.Active,
                StatusText = LiveStatus.Active
            };
            creator.Entities.Add(seed);
            await creator.SaveChangesAsync();
            var id = seed.Id;

            var target = new KingbaseConnectionStringBuilder(settings.ConnectionString);
            proxy = new LoopbackTcpProxy(target.Host, target.Port);
            await proxy.StartAsync();
            var proxied = new KingbaseConnectionStringBuilder(settings.ConnectionString)
            {
                Host = "127.0.0.1",
                Port = proxy.Port,
                Pooling = false
            };
            var interceptor = new AbortProxyOnCommandFailureInterceptor(proxy);
            var options = new DbContextOptionsBuilder<LiveContext>()
                .UseKingbase(proxied.ConnectionString, mode)
                .EnableKingbaseSchemaManagement(settings.Schema)
                .ReplaceService<IModelCacheKeyFactory, LiveModelCacheKeyFactory>()
                .AddInterceptors(interceptor)
                .IgnoreManyServiceProvidersWarning()
                .Options;
            context = new LiveContext(options, tableName, settings.Schema, mode);

            var missingTable = QuoteTable(mode, settings.Schema, tableName + "_missing");
            var primary = await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync();
                var tracked = await context.Entities.SingleAsync(entity => entity.Id == id);
                tracked.Name = "uncommitted-change";
                await context.SaveChangesAsync();
                interceptor.MissingTable = missingTable;
#pragma warning disable EF1003 // Test-generated provider-quoted missing identifier.
                await context.Database.ExecuteSqlRawAsync("SELECT * FROM " + missingTable);
#pragma warning restore EF1003
            });
            Assert.True(
                Contains<KingbaseException>(primary),
                $"Cleanup failure masked the primary driver error: {primary}");
            Assert.True(proxy.AbortCalls > 0, "The proxy was not aborted while cleaning up the failed transaction.");

            await context.Database.CloseConnectionAsync();
            context.ChangeTracker.Clear();
            var recovered = await context.Entities.AsNoTracking().SingleAsync(entity => entity.Id == id);
            Assert.Equal("cleanup-row", recovered.Name);
            Assert.Equal(10.00m, recovered.Amount);
            Assert.True(proxy.AcceptedConnections >= 2, "The context did not recover through a fresh connection.");
        }
        finally
        {
            if (context is not null)
            {
                await context.DisposeAsync();
            }
            if (proxy is not null)
            {
                await proxy.DisposeAsync();
            }
            await creator.CleanupAsync();
        }
    }

    private static string Quote(KingbaseCompatibilityMode mode, string identifier)
        => mode switch
        {
            KingbaseCompatibilityMode.PostgreSql or KingbaseCompatibilityMode.Oracle => "\"" + identifier + "\"",
            KingbaseCompatibilityMode.MySql => "`" + identifier + "`",
            KingbaseCompatibilityMode.SqlServer => "[" + identifier + "]",
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

    private static string QuoteTable(KingbaseCompatibilityMode mode, string schema, string table)
        => Quote(mode, schema) + "." + Quote(mode, table);

    private static bool Contains<TExpected>(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is TExpected)
            {
                return true;
            }
        }

        return false;
    }
}

public sealed class AbortProxyOnCommandFailureInterceptor : DbCommandInterceptor
{
    private readonly LoopbackTcpProxy _proxy;

    public AbortProxyOnCommandFailureInterceptor(LoopbackTcpProxy proxy) => _proxy = proxy;

    public string? MissingTable { get; set; }

    public override async Task CommandFailedAsync(
        DbCommand command,
        CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (MissingTable is { Length: > 0 } missing
            && command.CommandText.Contains(missing, StringComparison.Ordinal))
        {
            await _proxy.AbortConnectionsAsync();
        }
    }
}

public sealed class LoopbackTcpProxy : IAsyncDisposable
{
    private readonly string _targetHost;
    private readonly int _targetPort;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly List<TcpClient> _connections = [];
    private Task? _acceptLoop;
    private int _abortCalls;
    private int _acceptedConnections;

    public LoopbackTcpProxy(string targetHost, int targetPort)
    {
        _targetHost = targetHost;
        _targetPort = targetPort;
        _listener = new TcpListener(IPAddress.Loopback, 0);
    }

    public int Port { get; private set; }
    public int AcceptedConnections => Volatile.Read(ref _acceptedConnections);
    public int AbortCalls => Volatile.Read(ref _abortCalls);

    public Task StartAsync()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = AcceptLoopAsync();
        return Task.CompletedTask;
    }

    public Task AbortConnectionsAsync()
    {
        Interlocked.Increment(ref _abortCalls);
        List<TcpClient> snapshot;
        lock (_gate)
        {
            snapshot = [.. _connections];
        }

        foreach (var client in snapshot)
        {
            try
            {
                client.Close();
            }
            catch
            {
                // The relay task may already have closed this socket.
            }
        }

        return Task.CompletedTask;
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            Interlocked.Increment(ref _acceptedConnections);
            _ = RelayAsync(client);
        }
    }

    private async Task RelayAsync(TcpClient client)
    {
        using (client)
        {
            using var server = new TcpClient();
            try
            {
                await server.ConnectAsync(_targetHost, _targetPort, _stop.Token);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                return;
            }

            lock (_gate)
            {
                _connections.Add(client);
                _connections.Add(server);
            }

            using var relay = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            try
            {
                var clientToServer = client.GetStream().CopyToAsync(server.GetStream(), relay.Token);
                var serverToClient = server.GetStream().CopyToAsync(client.GetStream(), relay.Token);
                await Task.WhenAny(clientToServer, serverToClient);
                relay.Cancel();
                try
                {
                    await Task.WhenAll(clientToServer, serverToClient);
                }
                catch (Exception) when (relay.IsCancellationRequested || _stop.IsCancellationRequested)
                {
                }
                catch (IOException)
                {
                }
            }
            catch (Exception) when (relay.IsCancellationRequested || _stop.IsCancellationRequested)
            {
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                lock (_gate)
                {
                    _connections.Remove(client);
                    _connections.Remove(server);
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Stop();
        await AbortConnectionsAsync();
        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop;
            }
            catch
            {
                // Listener shutdown after the test.
            }
        }

        _stop.Dispose();
    }
}
