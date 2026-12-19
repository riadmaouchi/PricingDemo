using System.Buffers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.OptionQuotes;

public sealed partial class StreamingOptionQuoteSource(
    IVenueOptionTickerStream stream,
    IHttpClientFactory httpClientFactory,
    VenueSwitches venueSwitches,
    IOptions<OptionQuoteSourceOptions> sourceOptions,
    IRelayedUnderlyings relayedUnderlyings,
    TimeProvider timeProvider,
    MarketDataMetrics metrics,
    ILogger<StreamingOptionQuoteSource> logger) : IOptionQuoteSource
{
    private const int ReceiveBufferSize = 64 * 1024;

    public string Venue => stream.Venue;

    public IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesAsync(CancellationToken cancellationToken) =>
        RelayedUnderlyingsFollowing.FollowAsync(relayedUnderlyings, relayed => relayed.CurrentOptionUnderlyings(), StreamQuotesOfAsync, timeProvider, cancellationToken);

    private async IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesOfAsync(IReadOnlyList<string> followedUnderlyings, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var options = sourceOptions.Value;
        var updates = Channel.CreateBounded<OptionQuoteUpdate>(new BoundedChannelOptions(options.BufferedUpdates)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
        });
        using var stopFeeding = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var feeding = FeedEveryConnectionAsync(updates.Writer, options, followedUnderlyings, stopFeeding.Token);
        try
        {
            await foreach (var update in updates.Reader.ReadAllAsync(cancellationToken))
            {
                yield return update;
            }
        }
        finally
        {
            await stopFeeding.CancelAsync();
            await feeding.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task FeedEveryConnectionAsync(ChannelWriter<OptionQuoteUpdate> updates, OptionQuoteSourceOptions options, IReadOnlyList<string> followedUnderlyings, CancellationToken cancellationToken)
    {
        var underlyings = followedUnderlyings.ToArray();
        while (!cancellationToken.IsCancellationRequested)
        {
            if (!await venueSwitches.IsVenueEnabledAsync(stream.Venue, cancellationToken))
            {
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            IReadOnlyList<IVenueOptionTickerSession> sessions;
            try
            {
                sessions = await stream.OpenSessionsAsync(httpClientFactory.CreateClient(stream.Venue), underlyings, cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                LogSubscriptionFailed(exception, stream.Venue);
                metrics.RecordVenueQuoteUnavailable(stream.Venue);
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            LogConnected(stream.Venue, sessions.Count, sessions.Sum(session => session.Subscriptions.Count));
            if (sessions.Count == 0)
            {
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            await Task.WhenAll(sessions.Select((session, index) => StreamConnectionAsync(session, index * options.ConnectionSpacing, underlyings, updates, options, cancellationToken)));
        }
    }

    private async Task StreamConnectionAsync(
        IVenueOptionTickerSession session,
        TimeSpan openingDelay,
        IReadOnlyList<string> underlyings,
        ChannelWriter<OptionQuoteUpdate> updates,
        OptionQuoteSourceOptions options,
        CancellationToken cancellationToken)
    {
        await Task.Delay(openingDelay, timeProvider, cancellationToken);
        while (!cancellationToken.IsCancellationRequested && await venueSwitches.IsVenueEnabledAsync(stream.Venue, cancellationToken))
        {
            using var socket = new ClientWebSocket();
            socket.Options.KeepAliveInterval = options.KeepAliveInterval;
            using var connection = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (!await TryOpenAsync(socket, session, underlyings, connection.Token))
            {
                metrics.RecordVenueQuoteUnavailable(stream.Venue);
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            var keepingAlive = KeepAliveAsync(socket, options.ApplicationPingInterval, connection.Token);
            var messageBuffer = new ArrayBufferWriter<byte>(ReceiveBufferSize);
            while (socket.State == WebSocketState.Open)
            {
                if (!await TryReceiveWithinSilenceTimeoutAsync(socket, messageBuffer, options.SilenceTimeout, timeProvider, connection.Token))
                {
                    LogConnectionLost(stream.Venue, socket.CloseStatus?.ToString() ?? "no close handshake");
                    break;
                }

                foreach (var update in ReadQuotes(session, messageBuffer.WrittenSpan, timeProvider.GetUtcNow()))
                {
                    metrics.RecordVenueQuote(stream.Venue, update.UnderlyingSymbol);
                    await updates.WriteAsync(update, cancellationToken);
                }
            }

            await connection.CancelAsync();
            await keepingAlive.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
        }
    }

    public static IReadOnlyList<OptionQuoteUpdate> ReadQuotes(IVenueOptionTickerSession session, ReadOnlySpan<byte> message, DateTimeOffset receivedAt)
    {
        try
        {
            var reader = new Utf8JsonReader(message);
            if (!JsonDocument.TryParseValue(ref reader, out var document))
            {
                return [];
            }

            using (document)
            {
                return document.RootElement.ValueKind == JsonValueKind.Object ? session.ReadQuotes(document.RootElement, receivedAt) : [];
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    private async Task<bool> TryOpenAsync(ClientWebSocket socket, IVenueOptionTickerSession session, IReadOnlyList<string> underlyings, CancellationToken cancellationToken)
    {
        try
        {
            await VenueWebSockets.ConnectAsync(socket, stream.WebSocketAddressFor(underlyings), cancellationToken);
            foreach (var subscription in session.Subscriptions)
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes(subscription), WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            }

            return true;
        }
        catch (Exception exception) when (exception is WebSocketException or HttpRequestException)
        {
            LogSubscriptionFailed(exception, stream.Venue);
            return false;
        }
    }

    private async Task KeepAliveAsync(ClientWebSocket socket, TimeSpan interval, CancellationToken cancellationToken)
    {
        if (stream.KeepAliveMessage is not { } keepAlive)
        {
            return;
        }

        var ping = Encoding.UTF8.GetBytes(keepAlive);
        using var timer = new PeriodicTimer(interval, timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken) && socket.State == WebSocketState.Open)
        {
            await socket.SendAsync(ping, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }
    }

    private static async Task<bool> TryReceiveWithinSilenceTimeoutAsync(ClientWebSocket socket, ArrayBufferWriter<byte> messageBuffer, TimeSpan silenceTimeout, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        using var silence = new CancellationTokenSource(silenceTimeout, timeProvider);
        using var receiving = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, silence.Token);
        messageBuffer.ResetWrittenCount();
        ValueWebSocketReceiveResult result;
        do
        {
            try
            {
                result = await socket.ReceiveAsync(messageBuffer.GetMemory(ReceiveBufferSize), receiving.Token);
            }
            catch (Exception exception) when (exception is WebSocketException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                return false;
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return false;
            }

            messageBuffer.Advance(result.Count);
        }
        while (!result.EndOfMessage);

        return true;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Streaming option quotes from {Venue} over {ConnectionCount} connections with {SubscriptionCount} subscription messages")]
    private partial void LogConnected(string venue, int connectionCount, int subscriptionCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Option quote subscription to {Venue} failed")]
    private partial void LogSubscriptionFailed(Exception exception, string venue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Option quote stream of {Venue} lost or silent ({CloseStatus}), reconnecting")]
    private partial void LogConnectionLost(string venue, string closeStatus);
}
