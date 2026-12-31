using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using MarketData.Adapters;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Feeder.Tests;

public sealed class StreamingOptionQuoteSourceTests : IAsyncLifetime
{
    private const string Ticker = """{"symbol":"BTC-261225-60000-C","bid":"100","ask":"110"}""";

    private readonly ConcurrentQueue<string> subscriptionsReceived = new();
    private readonly ConcurrentQueue<bool> subscriptionsComplete = new();
    private readonly RecordingLogger logger = new();
    private WebApplication venue = null!;
    private int connections;

    public required Func<WebSocket, int, Task> Behaviour { get; set; } = (_, _) => Task.CompletedTask;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        venue = builder.Build();
        venue.UseWebSockets();
        venue.Map("/ws", async context =>
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var connection = Interlocked.Increment(ref connections);
            var buffer = new byte[4096];
            var received = await socket.ReceiveAsync(buffer, context.RequestAborted);
            subscriptionsReceived.Enqueue(Encoding.UTF8.GetString(buffer, 0, received.Count));
            subscriptionsComplete.Enqueue(received.EndOfMessage);
            await Behaviour(socket, connection);
        });
        await venue.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await venue.DisposeAsync();

    private Uri Address => new(venue.Urls.First().Replace("http://", "ws://", StringComparison.Ordinal) + "/ws");

    private StreamingOptionQuoteSource Source(TimeSpan silenceTimeout, string? keepAliveMessage = null, Func<int, Uri>? addressOfAttempt = null) =>
        new(
            new VenueForTests(addressOfAttempt ?? (_ => Address), keepAliveMessage),
            new ServiceCollection().AddHttpClient().BuildServiceProvider().GetRequiredService<IHttpClientFactory>(),
            new VenueSwitches(),
            Options.Create(new OptionQuoteSourceOptions { SilenceTimeout = silenceTimeout, ReconnectionDelay = TimeSpan.FromMilliseconds(50), ApplicationPingInterval = TimeSpan.FromMilliseconds(100), ConnectionSpacing = TimeSpan.Zero }),
            new ConfiguredUnderlyings(Options.Create(new MarketDataUnderlyingsOptions { Symbols = ["BTC"] })),
            TestClock.Current,
            new MarketDataMetrics(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>()),
            logger);

    private static async Task SendAsync(WebSocket socket, string message) =>
        await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, CancellationToken.None);

    private static async Task<List<OptionQuoteUpdate>> FirstQuotesAsync(StreamingOptionQuoteSource source, int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var quotes = new List<OptionQuoteUpdate>();
        await foreach (var quote in source.StreamQuotesAsync(timeout.Token))
        {
            quotes.Add(quote);
            if (quotes.Count == count)
            {
                break;
            }
        }

        return quotes;
    }

    [Fact]
    public async Task The_source_subscribes_then_yields_every_quote_the_venue_pushes()
    {
        Behaviour = async (socket, _) =>
        {
            await SendAsync(socket, Ticker);
            await SendAsync(socket, Ticker.Replace("\"100\"", "\"101\"", StringComparison.Ordinal));
            await Task.Delay(Timeout.Infinite, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        };

        var quotes = await FirstQuotesAsync(Source(TimeSpan.FromSeconds(30)), 2);

        quotes.Select(quote => quote.Quote.BidPrice).ShouldBe([100m, 101m]);
        subscriptionsReceived.ShouldHaveSingleItem().ShouldBe("""{"subscribe":"BTC"}""");
        subscriptionsComplete.ShouldAllBe(isComplete => isComplete);
        logger.Messages.ShouldContain("Streaming option quotes from test-venue over 1 connections with 1 subscription messages");
    }

    [Fact]
    public async Task A_venue_closing_the_connection_is_reconnected_and_subscribed_again()
    {
        Behaviour = async (socket, connection) =>
        {
            await SendAsync(socket, Ticker.Replace("\"100\"", $"\"{connection}00\"", StringComparison.Ordinal));
            if (connection == 1)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "maintenance", CancellationToken.None);
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        };

        var quotes = await FirstQuotesAsync(Source(TimeSpan.FromSeconds(30)), 2);

        quotes.Select(quote => quote.Quote.BidPrice).ShouldBe([100m, 200m]);
        subscriptionsReceived.Count.ShouldBe(2);
        logger.Messages.ShouldContain("Option quote stream of test-venue lost or silent (NormalClosure), reconnecting");
    }

    [Fact]
    public async Task A_venue_gone_silent_is_dropped_and_reconnected_after_the_silence_timeout()
    {
        Behaviour = async (socket, connection) =>
        {
            if (connection > 1)
            {
                await SendAsync(socket, Ticker);
            }

            Task clientLeaves = socket.ReceiveAsync(new byte[256], TestContext.Current.CancellationToken);
            await clientLeaves.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        };

        var quotes = await FirstQuotesAsync(Source(TimeSpan.FromMilliseconds(300)), 1);

        quotes.ShouldHaveSingleItem().Quote.BidPrice.ShouldBe(100m);
        subscriptionsReceived.Count.ShouldBeGreaterThanOrEqualTo(2);
        logger.Messages.ShouldContain("Option quote stream of test-venue lost or silent (no close handshake), reconnecting");
    }

    [Fact]
    public async Task The_source_pings_the_venue_at_its_application_interval_while_the_connection_lives()
    {
        var pings = new ConcurrentQueue<string>();
        Behaviour = async (socket, _) =>
        {
            await SendAsync(socket, Ticker);
            var buffer = new byte[256];
            while (pings.Count < 2)
            {
                var received = await socket.ReceiveAsync(buffer, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
                pings.Enqueue(Encoding.UTF8.GetString(buffer, 0, received.Count));
            }

            await SendAsync(socket, Ticker.Replace("\"100\"", "\"101\"", StringComparison.Ordinal));
            await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        };

        var quotes = await FirstQuotesAsync(Source(TimeSpan.FromSeconds(30), keepAliveMessage: """{"op":"ping"}"""), 2);

        quotes.Select(quote => quote.Quote.BidPrice).ShouldBe([100m, 101m]);
        pings.ShouldBe(["""{"op":"ping"}""", """{"op":"ping"}"""]);
    }

    [Fact]
    public async Task A_venue_that_cannot_be_reached_is_tried_again_until_it_answers()
    {
        using var closed = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        closed.Start();
        var unreachable = new Uri($"ws://127.0.0.1:{((System.Net.IPEndPoint)closed.LocalEndpoint).Port}/ws");
        closed.Stop();
        Behaviour = async (socket, _) =>
        {
            await SendAsync(socket, Ticker);
            await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        };

        var quotes = await FirstQuotesAsync(Source(TimeSpan.FromSeconds(30), addressOfAttempt: attempt => attempt < 2 ? unreachable : Address), 1);

        quotes.ShouldHaveSingleItem().Quote.BidPrice.ShouldBe(100m);
        logger.Messages.Count(message => message == "Option quote subscription to test-venue failed").ShouldBe(2);
    }

    [Fact]
    public async Task A_venue_message_that_is_not_a_json_object_carries_no_quote()
    {
        var session = (await new VenueForTests(_ => Address, null).OpenSessionsAsync(null!, ["BTC"], TestContext.Current.CancellationToken))[0];

        StreamingOptionQuoteSource.ReadQuotes(session, "[1,2]"u8, DateTimeOffset.UnixEpoch).ShouldBeEmpty();
        StreamingOptionQuoteSource.ReadQuotes(session, "{\"symbol\":"u8, DateTimeOffset.UnixEpoch).ShouldBeEmpty();
        StreamingOptionQuoteSource.ReadQuotes(session, ""u8, DateTimeOffset.UnixEpoch).ShouldBeEmpty();
        StreamingOptionQuoteSource.ReadQuotes(session, Encoding.UTF8.GetBytes(Ticker), DateTimeOffset.UnixEpoch).ShouldHaveSingleItem();
    }

    private sealed class RecordingLogger : ILogger<StreamingOptionQuoteSource>
    {
        private readonly ConcurrentQueue<string> messages = new();

        public IReadOnlyList<string> Messages => [.. messages];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            messages.Enqueue(formatter(state, exception));
    }

    private sealed class VenueForTests(Func<int, Uri> addressOfAttempt, string? keepAliveMessage) : IVenueOptionTickerStream
    {
        private int attempts;

        public string Venue => "test-venue";

        public string? KeepAliveMessage => keepAliveMessage;

        public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => addressOfAttempt(Interlocked.Increment(ref attempts) - 1);

        public Task<IReadOnlyList<IVenueOptionTickerSession>> OpenSessionsAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<IVenueOptionTickerSession>>([new Session()]);

        private sealed class Session : IVenueOptionTickerSession
        {
            public IReadOnlyList<string> Subscriptions => ["""{"subscribe":"BTC"}"""];

            public IReadOnlyList<OptionQuoteUpdate> ReadQuotes(JsonElement message, DateTimeOffset receivedAt) =>
                VenueOptionTickerParsing.Text(message, "symbol") is { } symbol && BinanceOptionTickerStream.TermsOf(symbol) is { } terms
                    ? [VenueOptionTickerParsing.Update("test-venue", symbol, terms, VenueOptionTickerParsing.PositiveDecimal(message, "bid"), VenueOptionTickerParsing.PositiveDecimal(message, "ask"), null, null, null, null, receivedAt)]
                    : [];
        }
    }
}
