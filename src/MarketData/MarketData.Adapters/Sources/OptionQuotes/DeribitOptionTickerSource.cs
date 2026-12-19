using System.Buffers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.OptionQuotes;

public sealed partial class DeribitOptionTickerSource(
    IHttpClientFactory httpClientFactory,
    VenueSwitches venueSwitches,
    IRelayedUnderlyings relayedUnderlyings,
    IOptions<OptionQuoteSourceOptions> sourceOptions,
    TimeProvider timeProvider,
    MarketDataMetrics metrics,
    ILogger<DeribitOptionTickerSource> logger) : IOptionQuoteSource
{
    private const int ReceiveBufferSize = 64 * 1024;

    public string Venue => DeribitOptionQuotes.Venue;

    private const string InstrumentStateChannel = "instrument.state.option.any";
    private const int HeartbeatIntervalInSeconds = 15;

    public IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesAsync(CancellationToken cancellationToken) =>
        RelayedUnderlyingsFollowing.FollowAsync(relayedUnderlyings, relayed => relayed.CurrentOptionUnderlyings(), StreamQuotesOfAsync, timeProvider, cancellationToken);

    private async IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesOfAsync(IReadOnlyList<string> followedUnderlyings, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var options = sourceOptions.Value;
        var followed = followedUnderlyings.ToHashSet(StringComparer.Ordinal);
        var updates = Channel.CreateBounded<OptionQuoteUpdate>(new BoundedChannelOptions(options.BufferedUpdates)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
        });
        using var stopFeeding = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var feeding = FeedEveryShardAsync(updates.Writer, followed, options, stopFeeding.Token);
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
            await Task.WhenAny(feeding);
        }
    }

    public static IEnumerable<string[]> InstrumentShards(IReadOnlyList<string> instrumentNames, int channelsPerConnection) =>
        instrumentNames.Chunk(Math.Max(channelsPerConnection, 1));

    private async Task FeedEveryShardAsync(ChannelWriter<OptionQuoteUpdate> updates, IReadOnlySet<string> followed, OptionQuoteSourceOptions options, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            IReadOnlyList<string> instruments;
            try
            {
                instruments = await ListFollowedInstrumentsAsync(followed, cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException)
            {
                LogSubscriptionFailed(exception);
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            var shards = InstrumentShards(instruments, options.ChannelsPerConnection).ToArray();
            LogSubscribed(instruments.Count, shards.Length);
            if (shards.Length == 0)
            {
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            await Task.WhenAll(shards.Select((shard, index) => StreamShardAsync(shard, followsNewListings: index == 0, updates, followed, options, cancellationToken)));
        }
    }

    private async Task StreamShardAsync(
        string[] shard,
        bool followsNewListings,
        ChannelWriter<OptionQuoteUpdate> updates,
        IReadOnlySet<string> followed,
        OptionQuoteSourceOptions options,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (!await venueSwitches.IsVenueEnabledAsync(Venue, cancellationToken))
            {
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            using var session = new ClientWebSocket();
            session.Options.KeepAliveInterval = TimeSpan.FromSeconds(HeartbeatIntervalInSeconds);
            session.Options.KeepAliveTimeout = TimeSpan.FromSeconds(2 * HeartbeatIntervalInSeconds);
            var conversation = new DeribitConversation(session);
            if (!await TryOpenSubscriptionsAsync(conversation, shard, followsNewListings, options, cancellationToken))
            {
                await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
                continue;
            }

            var messageBuffer = new ArrayBufferWriter<byte>(ReceiveBufferSize);
            while (session.State == WebSocketState.Open)
            {
                if (!await TryReceiveWholeMessageAsync(session, messageBuffer, cancellationToken))
                {
                    LogConnectionLost(shard.Length);
                    break;
                }

                switch (ReadNotification(messageBuffer.WrittenSpan, followed))
                {
                    case DeribitNotification.TickerQuoted(var update):
                        metrics.RecordVenueQuote(Venue, update.UnderlyingSymbol);
                        await updates.WriteAsync(update, cancellationToken);
                        break;
                    case DeribitNotification.OptionListed(var instrumentName):
                        LogOptionListed(instrumentName);
                        await conversation.SubscribeAsync([TickerChannel(instrumentName)], cancellationToken);
                        break;
                    case DeribitNotification.HeartbeatRequested:
                        await conversation.SendAsync("public/test", _ => { }, cancellationToken);
                        break;
                }
            }

            await Task.Delay(options.ReconnectionDelay, timeProvider, cancellationToken);
        }
    }

    public static DeribitNotification? ReadNotification(ReadOnlySpan<byte> message, IReadOnlySet<string> followedUnderlyings)
    {
        JsonDocument document;
        try
        {
            var reader = new Utf8JsonReader(message);
            if (!JsonDocument.TryParseValue(ref reader, out var parsed))
            {
                return null;
            }

            document = parsed;
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            return NotificationOf(document.RootElement, followedUnderlyings);
        }
    }

    private static DeribitNotification? NotificationOf(JsonElement root, IReadOnlySet<string> followedUnderlyings)
    {
        if (!root.TryGetProperty("method", out var method) || !root.TryGetProperty("params", out var parameters))
        {
            return null;
        }

        if (method.GetString() == "heartbeat")
        {
            return parameters.TryGetProperty("type", out var type) && type.GetString() == "test_request" ? new DeribitNotification.HeartbeatRequested() : null;
        }

        if (method.GetString() != "subscription" || !parameters.TryGetProperty("channel", out var channel) || !parameters.TryGetProperty("data", out var data))
        {
            return null;
        }

        return channel.GetString() == InstrumentStateChannel ? InstrumentStateNotification(data, followedUnderlyings) : TickerNotification(data, followedUnderlyings);
    }

    private static DeribitNotification.OptionListed? InstrumentStateNotification(JsonElement data, IReadOnlySet<string> followedUnderlyings)
    {
        var instrumentName = data.TryGetProperty("instrument_name", out var name) ? name.GetString() : null;
        var state = data.TryGetProperty("state", out var stateElement) ? stateElement.GetString() : null;
        return state is "created" or "started"
            && instrumentName is not null
            && DeribitOptionInstrument.TryParse(instrumentName, out var option)
            && followedUnderlyings.Contains(option.UnderlyingSymbol)
            ? new DeribitNotification.OptionListed(instrumentName)
            : null;
    }

    private static DeribitNotification.TickerQuoted? TickerNotification(JsonElement data, IReadOnlySet<string> followedUnderlyings)
    {
        var ticker = data.Deserialize(DeribitStreamJsonContext.Default.DeribitTicker);
        if (ticker is null)
        {
            return null;
        }

        var update = DeribitOptionQuotes.ToUpdate(
            ticker.InstrumentName,
            DeribitOptionQuotes.IsQuotedInDollars(ticker.InstrumentName),
            ticker.BestBidPrice,
            ticker.BestAskPrice,
            ticker.MarkPrice,
            ticker.MarkImpliedVolatility,
            ticker.IndexPrice,
            DateTimeOffset.FromUnixTimeMilliseconds(ticker.TimestampMilliseconds),
            followedUnderlyings,
            ticker.BestBidAmount,
            ticker.BestAskAmount,
            DeribitOptionQuotes.ForwardOf(ticker.UnderlyingPrice, ticker.UnderlyingIndex, ticker.IndexPrice));
        return update is null ? null : new DeribitNotification.TickerQuoted(update);
    }

    public static string TickerChannel(string instrumentName) => $"ticker.{instrumentName}.100ms";

    public static IEnumerable<string[]> SubscriptionBatches(IEnumerable<string> instrumentNames, int channelsPerSubscription) =>
        instrumentNames.Select(TickerChannel).Chunk(channelsPerSubscription);

    private async Task<bool> TryOpenSubscriptionsAsync(
        DeribitConversation conversation,
        string[] shard,
        bool followsNewListings,
        OptionQuoteSourceOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            await conversation.ConnectAsync(options.WebSocketAddress, cancellationToken);
            await conversation.SendAsync("public/set_heartbeat", writer => writer.WriteNumber("interval", HeartbeatIntervalInSeconds), cancellationToken);
            if (followsNewListings)
            {
                await conversation.SubscribeAsync([InstrumentStateChannel], cancellationToken);
            }

            foreach (var channels in SubscriptionBatches(shard, options.ChannelsPerSubscription))
            {
                await conversation.SubscribeAsync(channels, cancellationToken);
            }

            return true;
        }
        catch (Exception exception) when (exception is WebSocketException or HttpRequestException or JsonException)
        {
            LogSubscriptionFailed(exception);
            return false;
        }
    }

    private async Task<IReadOnlyList<string>> ListFollowedInstrumentsAsync(IReadOnlySet<string> followed, CancellationToken cancellationToken)
    {
        var httpClient = httpClientFactory.CreateClient(Venue);
        httpClient.BaseAddress = DeribitOptionQuoteSource.BaseAddress;
        var instruments = new List<string>();
        foreach (var currency in DeribitOptionQuotes.SettlementCurrencies)
        {
            var response = await httpClient.GetFromJsonAsync(
                $"public/get_instruments?currency={currency}&kind=option&expired=false", DeribitHttpJsonContext.Default.DeribitInstrumentsResponse, cancellationToken);
            instruments.AddRange((response?.Result ?? [])
                .Select(instrument => instrument.InstrumentName)
                .Where(name => DeribitOptionInstrument.TryParse(name, out var option) && followed.Contains(option.UnderlyingSymbol)));
        }

        return instruments;
    }

    private static async Task<bool> TryReceiveWholeMessageAsync(ClientWebSocket session, ArrayBufferWriter<byte> messageBuffer, CancellationToken cancellationToken)
    {
        messageBuffer.ResetWrittenCount();
        ValueWebSocketReceiveResult result;
        do
        {
            try
            {
                result = await session.ReceiveAsync(messageBuffer.GetMemory(ReceiveBufferSize), cancellationToken);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Subscribed to {InstrumentCount} Deribit option tickers over {ConnectionCount} connections")]
    private partial void LogSubscribed(int instrumentCount, int connectionCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deribit listed {InstrumentName}, subscribing to its ticker")]
    private partial void LogOptionListed(string instrumentName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deribit option ticker subscription failed")]
    private partial void LogSubscriptionFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deribit option ticker connection of {InstrumentCount} tickers lost, reconnecting")]
    private partial void LogConnectionLost(int instrumentCount);
}

public abstract record DeribitNotification
{
    public sealed record TickerQuoted(OptionQuoteUpdate Update) : DeribitNotification;

    public sealed record OptionListed(string InstrumentName) : DeribitNotification;

    public sealed record HeartbeatRequested : DeribitNotification;
}

internal sealed class DeribitConversation(ClientWebSocket session)
{
    private int requestId;

    public Task ConnectAsync(Uri address, CancellationToken cancellationToken) => VenueWebSockets.ConnectAsync(session, address, cancellationToken);

    public Task SubscribeAsync(string[] channels, CancellationToken cancellationToken) =>
        SendAsync("public/subscribe", writer => writer.StringArray("channels", channels), cancellationToken);

    public async Task SendAsync(string method, Action<Utf8JsonWriter> writeParameters, CancellationToken cancellationToken)
    {
        var request = VenueRequestJson.JsonRpcRequest(++requestId, method, writeParameters);
        await session.SendAsync(request, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
    }
}
