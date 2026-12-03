using System.Runtime.CompilerServices;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Tests;

public sealed class RelayVenueSpotQuotesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 22, 0, 0, TimeSpan.Zero);

    private static RelayVenueSpotQuotes Relay(RecordingVenueSpotPublisher publisher) => new([], publisher, new FakeTimeProvider(Now));

    [Fact]
    public async Task Publishes_each_venue_quote_once_with_the_venue_timestamp()
    {
        var publisher = new RecordingVenueSpotPublisher();
        var relay = Relay(publisher);
        relay.Record(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"));
        relay.Record(new UnderlyingPriceQuote("BTC", 60_050, Now.AddMilliseconds(3), "coinbase"));

        (await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(2);
        (await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        publisher.Published.ShouldBe(
            [new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"), new UnderlyingPriceQuote("BTC", 60_050, Now.AddMilliseconds(3), "coinbase")],
            ignoreOrder: true);
    }

    [Fact]
    public async Task A_broker_that_cannot_take_a_spot_neither_stops_the_relay_nor_holds_the_obsolete_spot()
    {
        var publisher = new RecordingVenueSpotPublisher { IsBrokerAvailable = false };
        var relay = Relay(publisher);
        relay.Record(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"));

        (await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        publisher.IsBrokerAvailable = true;
        relay.Record(new UnderlyingPriceQuote("BTC", 60_010, Now.AddMilliseconds(100), "binance"));
        (await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        publisher.Published.ShouldBe([new UnderlyingPriceQuote("BTC", 60_010, Now.AddMilliseconds(100), "binance")]);
    }

    [Fact]
    public async Task Conflates_the_ticks_of_a_venue_into_its_latest_between_two_publications()
    {
        var publisher = new RecordingVenueSpotPublisher();
        var relay = Relay(publisher);
        relay.Record(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"));
        relay.Record(new UnderlyingPriceQuote("BTC", 60_010, Now.AddMilliseconds(5), "binance"));
        relay.Record(new UnderlyingPriceQuote("BTC", 59_990, Now.AddMilliseconds(2), "binance"));

        await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken);

        publisher.Published.ShouldHaveSingleItem().Price.ShouldBe(60_010);
    }

    [Fact]
    public async Task A_repeated_venue_tick_is_not_published_again()
    {
        var publisher = new RecordingVenueSpotPublisher();
        var relay = Relay(publisher);
        relay.Record(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"));
        await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken);

        relay.Record(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"));

        (await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(double.NaN)]
    public async Task A_meaningless_price_is_never_published(double price)
    {
        var publisher = new RecordingVenueSpotPublisher();
        var relay = Relay(publisher);

        relay.Record(new UnderlyingPriceQuote("BTC", price, Now, "binance"));

        (await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task Relay_records_every_venue_source_and_publishes_on_each_interval()
    {
        var timeProvider = new FakeTimeProvider(Now);
        var publisher = new RecordingVenueSpotPublisher();
        var binance = new ScriptedVenueSource(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"));
        var coinbase = new ScriptedVenueSource(new UnderlyingPriceQuote("BTC", 60_200, Now, "coinbase"));
        var relay = new RelayVenueSpotQuotes([binance, coinbase], publisher, timeProvider);
        using var cancellation = new CancellationTokenSource();

        var running = relay.ExecuteAsync(TimeSpan.FromMilliseconds(100), cancellation.Token);
        await Task.WhenAll(binance.Delivered, coinbase.Delivered);
        timeProvider.Advance(TimeSpan.FromMilliseconds(100));
        await publisher.Publications(2).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(running);

        publisher.Published.Select(quote => quote.Source).ShouldBe(["binance", "coinbase"], ignoreOrder: true);
    }

    [Fact]
    public async Task A_relay_that_fails_to_publish_stops_following_its_venues_before_reporting_the_failure()
    {
        var timeProvider = new FakeTimeProvider(Now);
        var publisher = new RecordingVenueSpotPublisher { Failure = new InvalidOperationException("serializer broken") };
        var binance = new ScriptedVenueSource(new UnderlyingPriceQuote("BTC", 60_000, Now, "binance"));
        var relay = new RelayVenueSpotQuotes([binance], publisher, timeProvider);

        var running = relay.ExecuteAsync(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        await binance.Delivered.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (!running.IsCompleted)
        {
            timeProvider.Advance(TimeSpan.FromMilliseconds(100));
            await Task.WhenAny(running, Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token));
        }

        await Should.ThrowAsync<InvalidOperationException>(running);
        binance.Stopped.IsCompleted.ShouldBeTrue();
    }

    private sealed class RecordingVenueSpotPublisher : IVenueSpotPublisher
    {
        private readonly List<(int Count, TaskCompletionSource Reached)> waiters = [];

        public List<UnderlyingPriceQuote> Published { get; } = [];

        public Task Publications(int count)
        {
            lock (waiters)
            {
                var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                waiters.Add((count, reached));
                if (Published.Count >= count)
                {
                    reached.TrySetResult();
                }

                return reached.Task;
            }
        }

        public bool IsBrokerAvailable { get; set; } = true;

        public Exception? Failure { get; init; }

        public ValueTask<bool> PublishAsync(UnderlyingPriceQuote venueQuote, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            if (!IsBrokerAvailable)
            {
                return ValueTask.FromResult(false);
            }

            lock (waiters)
            {
                Published.Add(venueQuote);
                foreach (var (count, reached) in waiters)
                {
                    if (Published.Count >= count)
                    {
                        reached.TrySetResult();
                    }
                }
            }

            return ValueTask.FromResult(true);
        }
    }

    private sealed class ScriptedVenueSource(UnderlyingPriceQuote quote) : IUnderlyingPriceSource
    {
        private readonly TaskCompletionSource delivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Delivered => delivered.Task;

        public Task Stopped => stopped.Task;

        public async IAsyncEnumerable<UnderlyingPriceQuote> StreamQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            try
            {
                yield return quote;
                delivered.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            finally
            {
                stopped.TrySetResult();
            }
        }
    }
}
