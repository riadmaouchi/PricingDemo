using System.Globalization;
using MarketData.Contracts;
using MarketData.Entities;
using MarketData.UseCases.FeedSharing;
using Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace MarketData.Adapters.FeedSharing;

public sealed partial class OptionChainQuotesEdge(
    IMessageTransport transport,
    IConnectionMultiplexer valkey,
    IOptions<MarketDataEdgeOptions> edgeOptions,
    IOptions<FeedSharingOptions> sharingOptions,
    TimeProvider timeProvider,
    ILogger<OptionChainQuotesEdge> logger) : BackgroundService
{
    private static readonly TimeSpan LivenessRound = TimeSpan.FromSeconds(1);

    private readonly Dictionary<int, CancellationTokenSource> followedPartitions = [];

    public static RedisKey LivenessKeyOf(FeederPair pair) => $"{ValkeyInstrumentFeedClaims.KeyPrefix}pair-alive:{pair.Number.ToString(CultureInfo.InvariantCulture)}";

    public static ForwardedChain? ChainOf(IReadOnlyDictionary<string, string> headers) =>
        headers.TryGetValue(OptionChainQuotesHeaders.Venue, out var venue)
        && headers.TryGetValue(OptionChainQuotesHeaders.Chain, out var chain)
        && headers.TryGetValue(OptionChainQuotesHeaders.NewestQuote, out var newest)
        && long.TryParse(newest, NumberStyles.Integer, CultureInfo.InvariantCulture, out var utcTicks)
            ? new ForwardedChain(venue, chain, new DateTimeOffset(utcTicks, TimeSpan.Zero))
            : null;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var edge = edgeOptions.Value;
        var ordinal = sharingOptions.Value.ReplicaOrdinal;
        var ownPair = FeederPair.OfReplica(ordinal);
        var desk = new CoveredForwarding<IncomingMessage>(ordinal % 2, edge.CoverDelay);
        var watching = WatchTheLinkAsync(desk, ordinal, stoppingToken);
        var covering = CoverAsync(desk, edge.CoverDelay, stoppingToken);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await FollowOwnedPartitionsAsync(ownPair, ordinal, edge, desk, stoppingToken);
                await Task.Delay(LivenessRound, timeProvider, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            foreach (var following in followedPartitions.Values)
            {
                await following.CancelAsync();
                following.Dispose();
            }

            await Task.WhenAll(new[] { watching, covering }.Select(task => task.ContinueWith(_ => { }, TaskScheduler.Default)));
        }
    }

    private async Task FollowOwnedPartitionsAsync(FeederPair ownPair, int ordinal, MarketDataEdgeOptions edge, CoveredForwarding<IncomingMessage> desk, CancellationToken cancellationToken)
    {
        IReadOnlyList<int> owned;
        try
        {
            var database = valkey.GetDatabase();
            await database.StringSetAsync(LivenessKeyOf(ownPair), "1", edge.PairLiveness);
            var pairs = Enumerable.Range(0, edge.MaximumPairs).Select(number => new FeederPair(number)).ToArray();
            var alive = await database.StringGetAsync([.. pairs.Select(LivenessKeyOf)]);
            owned = EdgePartitions.PartitionsOf(ownPair, [.. pairs.Where((_, index) => alive[index].HasValue)], edge.Partitions);
        }
        catch (RedisException exception)
        {
            LogLivenessUnavailable(exception);
            return;
        }

        foreach (var lost in followedPartitions.Keys.Except(owned).ToArray())
        {
            await followedPartitions[lost].CancelAsync();
            followedPartitions[lost].Dispose();
            followedPartitions.Remove(lost);
        }

        foreach (var partition in owned.Where(partition => !followedPartitions.ContainsKey(partition)))
        {
            var following = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            followedPartitions[partition] = following;
            _ = Task.Run(() => ForwardPartitionAsync(partition, ordinal, desk, following.Token), CancellationToken.None);
        }
    }

    private async Task ForwardPartitionAsync(int partition, int ordinal, CoveredForwarding<IncomingMessage> desk, CancellationToken cancellationToken)
    {
        var subscription = new Subscription(MarketDataTopics.OptionChainQuotesOfPartition(partition), $"market-data-edge-{ordinal}", ConsumptionMode.Broadcast);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var copy in transport.ReceiveAsync(subscription, cancellationToken))
                {
                    if (ChainOf(copy.Headers) is { } chain && desk.Receive(chain, copy, timeProvider.GetUtcNow()) == CopyDecision.ForwardNow)
                    {
                        await ForwardAsync(copy, cancellationToken);
                    }

                    await copy.AcknowledgeAsync(cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogPartitionInterrupted(exception, partition);
                await Task.Delay(LivenessRound, timeProvider, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    private async Task WatchTheLinkAsync(CoveredForwarding<IncomingMessage> desk, int ordinal, CancellationToken cancellationToken)
    {
        var subscription = new Subscription(MarketDataTopics.OptionChainQuotes, $"market-data-edge-watch-{ordinal}", ConsumptionMode.Broadcast);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var forwarded in transport.ReceiveAsync(subscription, cancellationToken))
                {
                    if (ChainOf(forwarded.Headers) is { } chain)
                    {
                        desk.SawForwarded(chain);
                    }

                    await forwarded.AcknowledgeAsync(cancellationToken);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogLinkWatchInterrupted(exception);
                await Task.Delay(LivenessRound, timeProvider, cancellationToken);
            }
        }
    }

    private async Task CoverAsync(CoveredForwarding<IncomingMessage> desk, TimeSpan coverDelay, CancellationToken cancellationToken)
    {
        var tick = coverDelay / 5;
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(tick, timeProvider, cancellationToken);
            foreach (var copy in desk.DueForCover(timeProvider.GetUtcNow()))
            {
                try
                {
                    await ForwardAsync(copy, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogCoverFailed(exception);
                }
            }
        }
    }

    private ValueTask ForwardAsync(IncomingMessage copy, CancellationToken cancellationToken) =>
        transport.SendAsync(new OutgoingMessage(MarketDataTopics.OptionChainQuotes, copy.Key, Guid.CreateVersion7().ToString(), copy.Payload, copy.Headers), cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pair liveness unavailable in Valkey; the edge keeps the partitions it follows")]
    private partial void LogLivenessUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Forwarding of chain partition {Partition} interrupted; followed again within a second")]
    private partial void LogPartitionInterrupted(Exception exception, int partition);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Watching the forwarded chains interrupted; watched again within a second")]
    private partial void LogLinkWatchInterrupted(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A covered chain could not be forwarded; the next round brings it again")]
    private partial void LogCoverFailed(Exception exception);
}
