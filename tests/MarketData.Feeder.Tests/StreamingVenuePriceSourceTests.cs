using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using MarketData.Adapters;
using MarketData.Adapters.Sources.Venues;
using MarketData.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MarketData.Feeder.Tests;

public sealed class StreamingVenuePriceSourceTests : IAsyncLifetime
{
    private static readonly TimeSpan NeverSilent = TimeSpan.FromSeconds(30);

    private readonly ConcurrentQueue<string> subscriptionsReceived = new();
    private WebApplication venue = null!;
    private int connections;

    private Func<WebSocket, int, Task> behaviour = (_, _) => Task.CompletedTask;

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
            subscriptionsReceived.Enqueue(await ReceiveAsync(socket, context.RequestAborted));
            await behaviour(socket, connection);
        });
        await venue.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await venue.DisposeAsync();

    [Fact]
    public async Task The_spot_and_the_trades_of_the_followed_underlyings_are_told_in_the_order_the_venue_sent_them()
    {
        behaviour = async (socket, _) =>
        {
            await SendAsync(socket, """{"spot":["BTC",60000],"trades":[["BTC",60001],["DOGE",1],["BTC",0]]}""");
            await SendAsync(socket, "not a message");
            await SendAsync(socket, """{"spot":["DOGE",1]}""");
            await SendAsync(socket, """{"spot":["BTC",0]}""");
            await SendAsync(socket, """{"trades":[["BTC",60002],["BTC",60003]]}""");
            await StayOpenAsync(socket);
        };

        var quotes = await FirstQuotesAsync(NeverSilent, 4);

        quotes.Select(quote => (quote.UnderlyingSymbol, quote.Price, quote.IsTradeOnly)).ShouldBe(
            [("BTC", 60_000, false), ("BTC", 60_001, true), ("BTC", 60_002, true), ("BTC", 60_003, true)]);
        subscriptionsReceived.ShouldHaveSingleItem().ShouldBe("BTC");
    }

    [Fact]
    public async Task A_venue_closing_the_connection_is_reconnected_and_subscribed_again()
    {
        behaviour = async (socket, connection) =>
        {
            await SendAsync(socket, $$"""{"spot":["BTC",{{connection}}]}""");
            if (connection == 1)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "maintenance", CancellationToken.None);
                return;
            }

            await StayOpenAsync(socket);
        };

        var quotes = await FirstQuotesAsync(NeverSilent, 2);

        quotes.Select(quote => quote.Price).ShouldBe([1, 2]);
        subscriptionsReceived.ShouldBe(["BTC", "BTC"]);
    }

    [Fact]
    public async Task A_venue_gone_silent_is_dropped_and_reconnected()
    {
        behaviour = async (socket, connection) =>
        {
            if (connection > 1)
            {
                await SendAsync(socket, """{"spot":["BTC",60000]}""");
            }

            await StayOpenAsync(socket);
        };

        var quotes = await FirstQuotesAsync(TimeSpan.FromMilliseconds(300), 1);

        quotes.ShouldHaveSingleItem().Price.ShouldBe(60_000);
        subscriptionsReceived.Count.ShouldBeGreaterThanOrEqualTo(2);
    }

    private static async Task<string> ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var received = await socket.ReceiveAsync(buffer, cancellationToken);
        return Encoding.UTF8.GetString(buffer, 0, received.Count);
    }

    private static async Task SendAsync(WebSocket socket, string message) =>
        await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, CancellationToken.None);

    private static async Task StayOpenAsync(WebSocket socket)
    {
        Task clientLeaves = ReceiveAsync(socket, CancellationToken.None);
        await clientLeaves.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private async Task<List<UnderlyingPriceQuote>> FirstQuotesAsync(TimeSpan silenceTimeout, int count)
    {
        var address = new Uri(venue.Urls.First().Replace("http://", "ws://", StringComparison.Ordinal) + "/ws");
        var source = new StreamingVenuePriceSource(
            new VenueForTests(address),
            new VenueSwitches(),
            Options.Create(new VenueStreamingOptions { SilenceTimeout = silenceTimeout, ReconnectionDelay = TimeSpan.FromMilliseconds(50) }),
            new ConfiguredUnderlyings(Options.Create(new MarketDataUnderlyingsOptions { Symbols = ["BTC"] })),
            TestClock.Current,
            new MarketDataMetrics(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>()),
            NullLogger<StreamingVenuePriceSource>.Instance);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var quotes = new List<UnderlyingPriceQuote>();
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

    private sealed class VenueForTests(Uri address) : IVenuePriceStream
    {
        public string VenueName => "test-venue";

        public string? KeepAliveMessage => null;

        public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => address;

        public IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> underlyingSymbols) => [string.Join(',', underlyingSymbols)];

        public VenueTick? ReadTick(JsonElement message) =>
            message.TryGetProperty("spot", out var spot) ? TickOf(spot) : null;

        public IReadOnlyList<VenueTick> ReadTrades(JsonElement message) =>
            message.TryGetProperty("trades", out var trades) ? [.. trades.EnumerateArray().Select(TickOf)] : [];

        private static VenueTick TickOf(JsonElement tick) => new(tick[0].GetString()!, tick[1].GetDouble());
    }
}
