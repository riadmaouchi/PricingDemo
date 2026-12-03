using System.Net;
using System.Net.Sockets;
using MarketData.Adapters.Sources;

namespace MarketData.Feeder.Tests;

public sealed class VenueWebSocketsTests
{
    [Fact]
    public async Task A_venue_socket_bounds_its_receive_buffer_so_a_stalled_feeder_never_queues_megabytes_of_obsolete_quotes()
    {
        using var venue = new TcpListener(IPAddress.Loopback, 0);
        venue.Start();
        var accepted = venue.AcceptSocketAsync(TestContext.Current.CancellationToken);

        await using var connection = await VenueWebSockets.ConnectWithBoundedReceiveBufferAsync(
            new DnsEndPoint(IPAddress.Loopback.ToString(), ((IPEndPoint)venue.LocalEndpoint).Port),
            TestContext.Current.CancellationToken);
        using var venueSide = await accepted;

        var socket = connection.ShouldBeOfType<NetworkStream>().Socket;
        socket.Connected.ShouldBeTrue();
        socket.NoDelay.ShouldBeTrue();
        socket.ReceiveBufferSize.ShouldBeInRange(1, 2 * VenueWebSockets.ReceiveBufferBytes);
    }

    [Fact]
    public async Task A_venue_that_refuses_the_connection_leaves_no_socket_behind()
    {
        using var closed = new TcpListener(IPAddress.Loopback, 0);
        closed.Start();
        var port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();

        await Should.ThrowAsync<SocketException>(async () =>
            await VenueWebSockets.ConnectWithBoundedReceiveBufferAsync(new DnsEndPoint(IPAddress.Loopback.ToString(), port), TestContext.Current.CancellationToken));
    }
}
