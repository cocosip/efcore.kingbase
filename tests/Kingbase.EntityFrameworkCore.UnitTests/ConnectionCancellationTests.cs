using System.Data;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using KingbaseConnector;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Kingbase.EntityFrameworkCore.UnitTests;

public sealed class ConnectionCancellationTests
{
    [Fact]
    public async Task OpenConnection_cancellation_during_handshake_propagates_and_leaves_connection_closed()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var acceptedTask = listener.AcceptTcpClientAsync();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var connectionString =
                $"Host=127.0.0.1;Port={port};Database=test;Username=test;Password=test;"
                + "SSL Mode=Disable;Pooling=false;Timeout=2;Command Timeout=1;Compatibility Mode=PostgreSql";
            var options = new DbContextOptionsBuilder<TestContext>()
                .UseKingbase(connectionString, KingbaseCompatibilityMode.PostgreSql)
                .Options;
            await using var context = new TestContext(options);
            using var cancellation = new CancellationTokenSource();
            var openTask = context.Database.OpenConnectionAsync(cancellation.Token);
            using var accepted = await acceptedTask.WaitAsync(TimeSpan.FromSeconds(10));
            cancellation.Cancel();
            var exception = await Assert.ThrowsAnyAsync<Exception>(() => openTask);

            Assert.True(
                exception is OperationCanceledException or TimeoutException
                    || exception.InnerException is OperationCanceledException or TimeoutException or KingbaseException,
                $"Expected cancellation or transport failure, got {exception}");
            Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);

            accepted.Close();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => context.Database.OpenConnectionAsync(new CancellationToken(canceled: true)));
            Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);
        }
        finally
        {
            listener.Stop();
        }
    }
}
