using System.Buffers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.Venues;

public sealed partial class StreamingVenuePriceSource(
    IVenuePriceStream stream,
    VenueSwitches venueSwitches,
    IOptions<VenueStreamingOptions> streamingOptions,
    IRelayedUnderlyings relayedUnderlyings,
    TimeProvider timeProvider,
    MarketDataMetrics metrics,
    ILogger<StreamingVenuePriceSource> logger) : IUnderlyingPriceSource
{
    private const int ReceiveBufferSize = 16 * 1024;

    public IAsyncEnumerable<UnderlyingPriceQuote> StreamQuotesAsync(CancellationToken cancellationToken) =>
        RelayedUnderlyingsFollowing.FollowAsync(relayedUnderlyings, relayed => relayed.CurrentSpotUnderlyings(), StreamQuotesOfAsync, timeProvider, cancellationToken);

    private async IAsyncEnumerable<UnderlyingPriceQuote> StreamQuotesOfAsync(IReadOnlyList<string> followedUnderlyings, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var options = streamingOptions.Value;
        var underlyings = stream.SymbolsFollowedWith(followedUnderlyings).ToArray();
        var followed = underlyings.ToHashSet(StringComparer.Ordinal);
        while (!cancellationToken.IsCancellationRequested)
        {
            if (!await venueSwitches.IsVenueEnabledAsync(stream.VenueName, cancellationToken))
            {
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            using var session = new ClientWebSocket();
            session.Options.KeepAliveInterval = options.KeepAliveInterval;
            session.Options.KeepAliveTimeout = options.SilenceTimeout;
            using var connection = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (!await TryOpenAsync(session, underlyings, connection.Token))
            {
                metrics.RecordVenueQuoteUnavailable(stream.VenueName);
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            LogConnected(stream.VenueName, underlyings.Length);
            var keepingAlive = KeepAliveAsync(session, options.ApplicationPingInterval, connection.Token);
            await foreach (var quote in ReadUntilLostAsync(session, followed, options.SilenceTimeout, connection.Token))
            {
                yield return quote;
            }

            await connection.CancelAsync();
            await keepingAlive.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
        }
    }

    private async IAsyncEnumerable<UnderlyingPriceQuote> ReadUntilLostAsync(
        ClientWebSocket session,
        HashSet<string> followed,
        TimeSpan silenceTimeout,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var messageBuffer = new ArrayBufferWriter<byte>(ReceiveBufferSize);
        while (session.State == WebSocketState.Open)
        {
            if (!await TryReceiveWithinSilenceTimeoutAsync(session, messageBuffer, silenceTimeout, timeProvider, cancellationToken))
            {
                LogConnectionLost(stream.VenueName);
                yield break;
            }

            var (spot, trades) = Read(stream, messageBuffer.WrittenSpan);
            if (spot is { Price: > 0 } tick && followed.Contains(tick.UnderlyingSymbol))
            {
                metrics.RecordVenueQuote(stream.VenueName, tick.UnderlyingSymbol);
                yield return new UnderlyingPriceQuote(tick.UnderlyingSymbol, tick.Price, tick.QuotedAt ?? timeProvider.GetUtcNow(), stream.VenueName, TradedQuantity: tick.TradedQuantity);
            }

            foreach (var trade in trades.Where(trade => trade.Price > 0 && followed.Contains(trade.UnderlyingSymbol)))
            {
                yield return new UnderlyingPriceQuote(trade.UnderlyingSymbol, trade.Price, trade.QuotedAt ?? timeProvider.GetUtcNow(), stream.VenueName, TradedQuantity: trade.TradedQuantity, IsTradeOnly: true);
            }
        }
    }

    public static VenueTick? ReadTick(IVenuePriceStream stream, ReadOnlySpan<byte> message) => Read(stream, message).Spot;

    public static (VenueTick? Spot, IReadOnlyList<VenueTick> Trades) Read(IVenuePriceStream stream, ReadOnlySpan<byte> message)
    {
        try
        {
            var reader = new Utf8JsonReader(message);
            if (!JsonDocument.TryParseValue(ref reader, out var document))
            {
                return (null, []);
            }

            using (document)
            {
                return (stream.ReadTick(document.RootElement), stream.ReadTrades(document.RootElement));
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return (null, []);
        }
    }

    private async Task<bool> TryOpenAsync(ClientWebSocket session, IReadOnlyList<string> underlyings, CancellationToken cancellationToken)
    {
        try
        {
            await VenueWebSockets.ConnectAsync(session, stream.WebSocketAddressFor(underlyings), cancellationToken);
            foreach (var subscription in stream.SubscriptionsFor(underlyings))
            {
                await session.SendAsync(Encoding.UTF8.GetBytes(subscription), WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            }

            return true;
        }
        catch (Exception exception) when (exception is WebSocketException or HttpRequestException)
        {
            LogSubscriptionFailed(exception, stream.VenueName);
            return false;
        }
    }

    private async Task KeepAliveAsync(ClientWebSocket session, TimeSpan interval, CancellationToken cancellationToken)
    {
        if (stream.KeepAliveMessage is not { } keepAlive)
        {
            return;
        }

        var ping = Encoding.UTF8.GetBytes(keepAlive);
        using var timer = new PeriodicTimer(interval, timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken) && session.State == WebSocketState.Open)
        {
            await session.SendAsync(ping, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }
    }

    private static async Task<bool> TryReceiveWithinSilenceTimeoutAsync(
        ClientWebSocket session,
        ArrayBufferWriter<byte> messageBuffer,
        TimeSpan silenceTimeout,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        using var silence = new CancellationTokenSource(silenceTimeout, timeProvider);
        using var receiving = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, silence.Token);
        messageBuffer.ResetWrittenCount();
        ValueWebSocketReceiveResult result;
        do
        {
            try
            {
                result = await session.ReceiveAsync(messageBuffer.GetMemory(ReceiveBufferSize), receiving.Token);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Streaming {UnderlyingCount} spot prices from {Venue}")]
    private partial void LogConnected(string venue, int underlyingCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Spot price subscription to {Venue} failed")]
    private partial void LogSubscriptionFailed(Exception exception, string venue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Spot price stream of {Venue} lost or silent, reconnecting")]
    private partial void LogConnectionLost(string venue);
}

public sealed class VenueStreamingOptions
{
    public VenuePriceDelivery Delivery { get; set; } = VenuePriceDelivery.RealTime;

    public TimeSpan ReconnectionDelay { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan ApplicationPingInterval { get; set; } = TimeSpan.FromSeconds(20);

    public TimeSpan SilenceTimeout { get; set; } = TimeSpan.FromSeconds(60);
}

public enum VenuePriceDelivery
{
    RealTime,
    Polling,
}
