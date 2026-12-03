using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;

namespace MarketData.Adapters.Sources;

public static class VenueWebSockets
{
    public const int ReceiveBufferBytes = 512 * 1024;

    private static readonly HttpMessageInvoker BoundedReceiveBufferInvoker = new(new SocketsHttpHandler
    {
        ConnectCallback = (context, cancellationToken) => ConnectWithBoundedReceiveBufferAsync(context.DnsEndPoint, cancellationToken),
    });

    public static Task ConnectAsync(ClientWebSocket webSocket, Uri address, CancellationToken cancellationToken) =>
        webSocket.ConnectAsync(address, BoundedReceiveBufferInvoker, cancellationToken);

    public static async ValueTask<Stream> ConnectWithBoundedReceiveBufferAsync(DnsEndPoint venue, CancellationToken cancellationToken)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, ReceiveBufferSize = ReceiveBufferBytes };
        try
        {
            await socket.ConnectAsync(venue, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
