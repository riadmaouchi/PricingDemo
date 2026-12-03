using System.Buffers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources;

public sealed partial class DeribitUnderlyingPriceSource(
    IOptions<DeribitPriceSourceOptions> options,
    VenueSwitches venueSwitches,
    TimeProvider timeProvider,
    ILogger<DeribitUnderlyingPriceSource> logger) : IUnderlyingPriceSource
{
    public const string SourceName = "deribit";
    private const string PriceIndexChannelPrefix = "deribit_price_index.";
    private const int ReceiveBufferSize = 16 * 1024;

    public async IAsyncEnumerable<UnderlyingPriceQuote> StreamQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await using var session = new DeribitSession(options.Value);
            if (!await TryOpenSubscriptionAsync(session, cancellationToken))
            {
                await Task.Delay(options.Value.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            while (await session.TryReceiveQuoteAsync(cancellationToken) is { } quote)
            {
                if (await venueSwitches.IsVenueEnabledAsync(SourceName, cancellationToken))
                {
                    yield return quote;
                }
            }

            LogConnectionLost();
            await Task.Delay(options.Value.ReconnectionDelay, timeProvider, cancellationToken);
        }
    }

    private async Task<bool> TryOpenSubscriptionAsync(DeribitSession session, CancellationToken cancellationToken)
    {
        try
        {
            await session.SubscribeToPriceIndexesAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is WebSocketException or HttpRequestException)
        {
            LogSubscriptionFailed(exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deribit price index subscription failed")]
    private partial void LogSubscriptionFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deribit connection lost, reconnecting")]
    private partial void LogConnectionLost();

    private sealed class DeribitSession(DeribitPriceSourceOptions options) : IAsyncDisposable
    {
        private readonly ClientWebSocket webSocket = new();
        private readonly ArrayBufferWriter<byte> messageBuffer = new(ReceiveBufferSize);

        public async Task SubscribeToPriceIndexesAsync(CancellationToken cancellationToken)
        {
            await VenueWebSockets.ConnectAsync(webSocket, options.WebSocketAddress, cancellationToken);
            var subscribeRequest = VenueRequestJson.JsonRpcRequest(1, "public/subscribe", writer =>
                writer.StringArray("channels", options.EffectivePriceIndexes.Select(index => PriceIndexChannelPrefix + index)));
            await webSocket.SendAsync(subscribeRequest, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }

        public async Task<UnderlyingPriceQuote?> TryReceiveQuoteAsync(CancellationToken cancellationToken)
        {
            while (webSocket.State == WebSocketState.Open)
            {
                if (!await TryReceiveWholeMessageAsync(cancellationToken))
                {
                    return null;
                }

                if (TryReadPriceIndexQuote(messageBuffer.WrittenSpan) is { } quote)
                {
                    return quote;
                }
            }

            return null;
        }

        public async ValueTask DisposeAsync()
        {
            if (webSocket.State == WebSocketState.Open)
            {
                await webSocket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
            }

            webSocket.Dispose();
        }

        private async Task<bool> TryReceiveWholeMessageAsync(CancellationToken cancellationToken)
        {
            messageBuffer.ResetWrittenCount();
            ValueWebSocketReceiveResult result;
            do
            {
                try
                {
                    result = await webSocket.ReceiveAsync(messageBuffer.GetMemory(ReceiveBufferSize), cancellationToken);
                }
                catch (WebSocketException)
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

        private static UnderlyingPriceQuote? TryReadPriceIndexQuote(ReadOnlySpan<byte> message)
        {
            using var document = JsonDocument.Parse(message.ToArray());
            if (!document.RootElement.TryGetProperty("params", out var parameters)
                || !parameters.TryGetProperty("data", out var data)
                || !data.TryGetProperty("index_name", out var indexName)
                || !data.TryGetProperty("price", out var price)
                || !data.TryGetProperty("timestamp", out var timestamp))
            {
                return null;
            }

            var underlyingSymbol = indexName.GetString()!.Split('_')[0].ToUpperInvariant();
            return new UnderlyingPriceQuote(underlyingSymbol, price.GetDouble(), DateTimeOffset.FromUnixTimeMilliseconds(timestamp.GetInt64()), SourceName);
        }
    }
}
