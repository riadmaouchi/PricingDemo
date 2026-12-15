using System.Collections.Concurrent;
using System.Globalization;
using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using MarketData.Adapters.FeedSharing;
using MarketData.Contracts;
using MarketData.Entities;
using Messaging;
using Messaging.Nats;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using StackExchange.Redis;
using Testcontainers.Nats;
using Testcontainers.Redis;

namespace MarketData.ContractTests;

public sealed class OptionChainQuotesEdgeTests : IAsyncLifetime
{
    private const int Partitions = 4;
    private static readonly TimeSpan CoverDelay = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan RoundInterval = TimeSpan.FromSeconds(1);

    private readonly NatsContainer broker = new NatsBuilder("nats:2.15.3").Build();
    private readonly RedisContainer store = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();
    private readonly List<NatsConnection> connections = [];
    private ConnectionMultiplexer? valkey;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(broker.StartAsync(TestContext.Current.CancellationToken), store.StartAsync(TestContext.Current.CancellationToken));
        valkey = await ConnectionMultiplexer.ConnectAsync(store.GetConnectionString());
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var connection in connections)
        {
            await connection.DisposeAsync();
        }

        if (valkey is not null)
        {
            await valkey.DisposeAsync();
        }

        await Task.WhenAll(broker.DisposeAsync().AsTask(), store.DisposeAsync().AsTask());
    }

    private NatsMessageTransport Transport()
    {
        var connection = new NatsConnection(new NatsOpts { Url = broker.GetConnectionString() });
        connections.Add(connection);
        return new NatsMessageTransport(connection, Options.Create(new NatsTransportOptions()));
    }

    private OptionChainQuotesEdge Edge(int ordinal) => new(
        Transport(),
        valkey!,
        Options.Create(new MarketDataEdgeOptions { Enabled = true, Partitions = Partitions, MaximumPairs = 4, CoverDelay = CoverDelay }),
        Options.Create(new FeedSharingOptions { Enabled = true, ReplicaOrdinal = ordinal }),
        TestClock.Current,
        NullLogger<OptionChainQuotesEdge>.Instance);

    private static OutgoingMessage CopyOf(string chain, DateTimeOffset newestQuote, string feeder) => new(
        MarketDataTopics.OptionChainQuotesOfPartition(ChainPartitions.PartitionOf(chain, Partitions)),
        $"{chain}|deribit",
        Guid.NewGuid().ToString(),
        System.Text.Encoding.UTF8.GetBytes($"{chain} {newestQuote:O} from {feeder}"),
        new Dictionary<string, string>
        {
            [OptionChainQuotesHeaders.Venue] = "deribit",
            [OptionChainQuotesHeaders.Chain] = chain,
            [OptionChainQuotesHeaders.NewestQuote] = newestQuote.UtcTicks.ToString(CultureInfo.InvariantCulture),
        });

    [Fact]
    public async Task Each_round_crosses_the_link_once_and_still_once_after_the_member_responsible_for_it_stops()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var feeders = Transport();
        var crossings = new ConcurrentDictionary<(string Chain, string NewestQuote), int>();
        using var stopPricing = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var pricingStops = stopPricing.Token;
        var pricing = Task.Run(async () =>
        {
            await foreach (var crossed in Transport().ReceiveAsync(new Subscription(MarketDataTopics.OptionChainQuotes, "pricing", ConsumptionMode.Broadcast), pricingStops))
            {
                crossings.AddOrUpdate((crossed.Headers[OptionChainQuotesHeaders.Chain], crossed.Headers[OptionChainQuotesHeaders.NewestQuote]), 1, (_, count) => count + 1);
            }
        }, CancellationToken.None);
        var edges = new[] { Edge(0), Edge(1) };
        foreach (var edge in edges)
        {
            await edge.StartAsync(cancellation);
        }

        string[] chains = [.. Enumerable.Range(0, 24).Select(index => $"UND{index}:2026-12-19")];
        var start = TestClock.Current.GetUtcNow();
        var published = 0;

        async Task PublishRoundsAsync(int from, int to)
        {
            for (var round = from; round < to; round++)
            {
                var newestQuote = start + (RoundInterval * round);
                foreach (var chain in chains)
                {
                    await feeders.SendAsync(CopyOf(chain, newestQuote, "feeder A"), cancellation);
                    await feeders.SendAsync(CopyOf(chain, newestQuote, "feeder B"), cancellation);
                    published += 2;
                }

                await Task.Delay(RoundInterval, cancellation);
            }
        }

        await WaitUntilAsync(async () =>
        {
            await feeders.SendAsync(CopyOf(chains[0], start.AddMilliseconds(-1), "warm up"), cancellation);
            await Task.Delay(TimeSpan.FromMilliseconds(200), cancellation);
            return crossings.Keys.Any(crossing => crossing.Chain == chains[0]);
        });
        crossings.Clear();
        await PublishRoundsAsync(0, 8);
        await WaitUntilAsync(() => Task.FromResult(crossings.Count == chains.Length * 8));

        await edges[0].StopAsync(cancellation);
        await PublishRoundsAsync(8, 16);
        await WaitUntilAsync(() => Task.FromResult(crossings.Count == chains.Length * 16));
        await Task.Delay(CoverDelay * 4, cancellation);

        await stopPricing.CancelAsync();
        await edges[1].StopAsync(cancellation);
        await pricing.ContinueWith(_ => { }, TaskScheduler.Default);
        crossings.Count.ShouldBe(chains.Length * 16, "every chain crosses the link at every round, before and after a member stops");
        crossings.Values.ShouldAllBe(count => count == 1, "the two copies of a round cross the link once");
        TestContext.Current.SendDiagnosticMessage($"feeders published {published} copies, {crossings.Values.Sum()} crossed the link");
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var giveUpAt = TestClock.Current.GetUtcNow().AddSeconds(30);
        while (!await condition())
        {
            if (TestClock.Current.GetUtcNow() > giveUpAt)
            {
                throw new TimeoutException("The edge did not forward what was expected in time.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }
}
