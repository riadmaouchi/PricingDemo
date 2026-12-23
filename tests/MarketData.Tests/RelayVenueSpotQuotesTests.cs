using System.Runtime.CompilerServices;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Tests;

public sealed class RelayVenueSpotQuotesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 22, 0, 0, TimeSpan.Zero);

    private static RelayVenueSpotQuotes Relay(RecordingVenueSpotPublisher publisher) => new([], publisher, new RecordingTradedVolumePublisher(), new FakeTimeProvider(Now));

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
        var relay = new RelayVenueSpotQuotes([binance, coinbase], publisher, new RecordingTradedVolumePublisher(), timeProvider);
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
        var relay = new RelayVenueSpotQuotes([binance], publisher, new RecordingTradedVolumePublisher(), timeProvider);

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

    [Fact]
    public async Task Each_finished_second_of_trades_is_published_once_after_its_grace_and_a_refused_one_waits_for_the_next_round()
    {
        var clock = new FakeTimeProvider(Now);
        var traded = new RecordingTradedVolumePublisher();
        var relay = new RelayVenueSpotQuotes([], new RecordingVenueSpotPublisher(), traded, clock);
        relay.Record(new UnderlyingPriceQuote("BTC", 60_000, Now.AddMilliseconds(100), "binance", TradedQuantity: 0.5));
        relay.Record(new UnderlyingPriceQuote("BTC", 60_010, Now.AddMilliseconds(900), "binance", TradedQuantity: 1.5));
        relay.Record(new UnderlyingPriceQuote("BTC", 60_020, Now.AddMilliseconds(950), "bybit"));

        (await relay.PublishFinishedTradedSecondsAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        clock.Advance(TimeSpan.FromSeconds(3));
        traded.Refusing = true;
        (await relay.PublishFinishedTradedSecondsAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        traded.Refusing = false;
        (await relay.PublishFinishedTradedSecondsAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        (await relay.PublishFinishedTradedSecondsAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        traded.Published.ShouldBe([new TradedSecond("BTC", "binance", Now, 2, 60_000, 60_010, 60_007.5, 2)]);
    }

    [Fact]
    public async Task A_trade_that_is_no_spot_price_counts_in_the_volume_and_never_moves_the_spot()
    {
        var clock = new FakeTimeProvider(Now);
        var spot = new RecordingVenueSpotPublisher();
        var traded = new RecordingTradedVolumePublisher();
        var relay = new RelayVenueSpotQuotes([], spot, traded, clock);
        relay.Record(new UnderlyingPriceQuote("BTC", 60_000, Now, "kraken"));
        relay.Record(new UnderlyingPriceQuote("BTC", 59_000, Now.AddMilliseconds(500), "kraken", TradedQuantity: 2, IsTradeOnly: true));

        await relay.PublishChangedVenueQuotesAsync(TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(3));
        await relay.PublishFinishedTradedSecondsAsync(TestContext.Current.CancellationToken);

        spot.Published.ShouldHaveSingleItem().Price.ShouldBe(60_000);
        traded.Published.ShouldHaveSingleItem().ShouldBe(new TradedSecond("BTC", "kraken", Now, 2, 59_000, 59_000, 59_000, 1));
    }

    [Fact]
    public async Task At_most_ten_thousand_seconds_wait_for_a_broker_that_refuses_them_the_oldest_dropped_first()
    {
        var clock = new FakeTimeProvider(Now);
        var traded = new RecordingTradedVolumePublisher { Refusing = true };
        var relay = new RelayVenueSpotQuotes([], new RecordingVenueSpotPublisher(), traded, clock);
        for (var second = 0; second <= RelayVenueSpotQuotes.MostTradedSecondsWaiting; second++)
        {
            relay.Record(new UnderlyingPriceQuote("BTC", 60_000, Now.AddSeconds(second), "binance", TradedQuantity: 1));
        }

        clock.Advance(TimeSpan.FromSeconds(RelayVenueSpotQuotes.MostTradedSecondsWaiting + 3));
        await relay.PublishFinishedTradedSecondsAsync(TestContext.Current.CancellationToken);
        traded.Refusing = false;

        (await relay.PublishFinishedTradedSecondsAsync(TestContext.Current.CancellationToken)).ShouldBe(RelayVenueSpotQuotes.MostTradedSecondsWaiting);
        traded.Published[0].StartsAt.ShouldBe(Now.AddSeconds(1));
    }

    private sealed class RecordingTradedVolumePublisher : IVenueTradedVolumePublisher
    {
        public List<TradedSecond> Published { get; } = [];

        public bool Refusing { get; set; }

        public ValueTask<bool> PublishAsync(TradedSecond tradedSecond, CancellationToken cancellationToken)
        {
            if (Refusing)
            {
                return ValueTask.FromResult(false);
            }

            Published.Add(tradedSecond);
            return ValueTask.FromResult(true);
        }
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
