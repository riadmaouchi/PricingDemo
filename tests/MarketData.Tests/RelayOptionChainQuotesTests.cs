using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Tests;

public sealed class RelayOptionChainQuotesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 16, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    private sealed class SilentVenue : IOptionQuoteSource
    {
        public string Venue => "deribit";

        public async IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class RecordingPublisher : IOptionChainQuotesPublisher
    {
        public List<OptionChainQuotes> Published { get; } = [];

        private readonly TaskCompletionSource firstPublication = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsBrokerAvailable { get; set; } = true;

        public Exception? Failure { get; init; }

        public int Attempts { get; private set; }

        public Task FirstPublication => firstPublication.Task;

        public ValueTask<bool> PublishAsync(OptionChainQuotes chainQuotes, CancellationToken cancellationToken)
        {
            Attempts++;
            if (Failure is not null)
            {
                throw Failure;
            }

            firstPublication.TrySetResult();
            if (IsBrokerAvailable)
            {
                Published.Add(chainQuotes);
            }

            return ValueTask.FromResult(IsBrokerAvailable);
        }
    }

    private sealed class ScriptedVenue(OptionQuoteUpdate update) : IOptionQuoteSource
    {
        private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Venue => update.Venue;

        public Task Stopped => stopped.Task;

        public async IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            try
            {
                yield return update;
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            finally
            {
                stopped.TrySetResult();
            }
        }
    }

    private static OptionQuoteUpdate Tick(string symbol, decimal strike, decimal bid, DateTimeOffset quotedAt, DateOnly? expiry = null) =>
        new("BTC", expiry ?? Christmas, "deribit", quotedAt,
            new ListedOptionQuote(symbol, strike, QuotedOptionRight.Call, bid, bid + 50m, null, 0.55));

    private static RelayOptionChainQuotes Relay(RecordingPublisher publisher) => new([new SilentVenue()], publisher, new RelayingEveryUnderlying(), new NothingAtTheEndOfARound(), new FakeTimeProvider(Now));

    [Fact]
    public async Task Relay_records_every_venue_and_publishes_the_changed_chains_on_each_interval()
    {
        var timeProvider = new FakeTimeProvider(Now);
        var publisher = new RecordingPublisher();
        var venue = new ScriptedVenue(Tick("BTC-25DEC26-60000-C", 60_000m, 100m, Now));
        var relay = new RelayOptionChainQuotes([venue], publisher, new RelayingEveryUnderlying(), new NothingAtTheEndOfARound(), timeProvider);
        using var cancellation = new CancellationTokenSource();

        var running = relay.ExecuteAsync(TimeSpan.FromMilliseconds(100), cancellation.Token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (!publisher.FirstPublication.IsCompleted)
        {
            timeProvider.Advance(TimeSpan.FromMilliseconds(100));
            await Task.WhenAny(publisher.FirstPublication, Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token));
        }

        await cancellation.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(running);
        publisher.Published.ShouldHaveSingleItem().Venue.ShouldBe("deribit");
        venue.Stopped.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task A_relay_that_fails_to_publish_stops_following_its_venues_before_reporting_the_failure()
    {
        var timeProvider = new FakeTimeProvider(Now);
        var publisher = new RecordingPublisher { Failure = new InvalidOperationException("serializer broken") };
        var venue = new ScriptedVenue(Tick("BTC-25DEC26-60000-C", 60_000m, 100m, Now));
        var relay = new RelayOptionChainQuotes([venue], publisher, new RelayingEveryUnderlying(), new NothingAtTheEndOfARound(), timeProvider);

        var running = relay.ExecuteAsync(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (!running.IsCompleted)
        {
            timeProvider.Advance(TimeSpan.FromMilliseconds(100));
            await Task.WhenAny(running, Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token));
        }

        await Should.ThrowAsync<InvalidOperationException>(running);
        venue.Stopped.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task A_broker_that_cannot_take_the_quotes_stops_the_round_and_the_chains_go_out_again_once_they_change()
    {
        var publisher = new RecordingPublisher { IsBrokerAvailable = false };
        var relay = Relay(publisher);
        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 100m, Now));
        relay.Record(Tick("BTC-29JAN27-60000-C", 60_000m, 200m, Now, new DateOnly(2027, 1, 29)));

        (await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        publisher.Attempts.ShouldBe(1);

        publisher.IsBrokerAvailable = true;
        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 101m, Now.AddSeconds(1)));
        (await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        publisher.Published.ShouldHaveSingleItem().Quotes.ShouldHaveSingleItem().BidPrice.ShouldBe(101m);
    }

    [Fact]
    public async Task Publishes_a_chain_only_when_one_of_its_quotes_moved()
    {
        var publisher = new RecordingPublisher();
        var relay = Relay(publisher);

        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 2_400m, Now));
        (await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 2_400m, Now.AddMilliseconds(100)));
        (await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 2_410m, Now.AddMilliseconds(200)));
        (await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(1);

        publisher.Published.Select(chain => chain.Quotes[0].BidPrice).ShouldBe([2_400m, 2_410m]);
    }

    [Fact]
    public async Task Conflates_every_tick_received_between_two_publications_into_the_latest_whole_chain()
    {
        var publisher = new RecordingPublisher();
        var relay = Relay(publisher);

        relay.Record(Tick("BTC-25DEC26-65000-C", 65_000m, 1_200m, Now));
        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 2_400m, Now.AddMilliseconds(100)));
        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 2_420m, Now.AddMilliseconds(200)));
        await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken);
        relay.Record(Tick("BTC-25DEC26-65000-C", 65_000m, 1_210m, Now.AddMilliseconds(300)));
        await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken);

        publisher.Published.Count.ShouldBe(2);
        publisher.Published[0].Quotes.Select(quote => (quote.Strike, quote.BidPrice)).ShouldBe([(60_000m, (decimal?)2_420m), (65_000m, 1_200m)]);
        publisher.Published[0].QuotedAt.ShouldBe(Now.AddMilliseconds(200));
        publisher.Published[1].Quotes.Select(quote => quote.BidPrice).ShouldBe([2_420m, 1_210m]);
    }

    [Fact]
    public async Task Only_the_chain_that_moved_is_published()
    {
        var publisher = new RecordingPublisher();
        var relay = Relay(publisher);
        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 2_400m, Now));
        relay.Record(Tick("BTC-27NOV26-60000-C", 60_000m, 300m, Now, new DateOnly(2026, 11, 27)));
        await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken);

        relay.Record(Tick("BTC-27NOV26-60000-C", 60_000m, 310m, Now.AddMilliseconds(100), new DateOnly(2026, 11, 27)));
        await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken);

        publisher.Published.Count.ShouldBe(3);
        publisher.Published[2].ExpiryDate.ShouldBe(new DateOnly(2026, 11, 27));
    }

    [Fact]
    public async Task A_venue_with_nothing_to_say_publishes_nothing() =>
        (await Relay(new RecordingPublisher()).PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

    [Fact]
    public async Task A_chain_this_feeder_does_not_relay_is_never_published()
    {
        var publisher = new RecordingPublisher();
        var relay = new RelayOptionChainQuotes([new SilentVenue()], publisher, new RelayingNoChain(), new NothingAtTheEndOfARound(), new FakeTimeProvider(Now));
        relay.Record(Tick("BTC-25DEC26-60000-C", 60_000m, 100m, Now));

        (await relay.PublishChangedChainQuotesAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        publisher.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_round_starts_on_the_clock_and_reports_its_end_with_the_time_it_started()
    {
        var timeProvider = new FakeTimeProvider(Now.AddMilliseconds(30));
        var roundEnd = new RecordingRoundEnd();
        var relay = new RelayOptionChainQuotes([new SilentVenue()], new RecordingPublisher(), new RelayingEveryUnderlying(), roundEnd, timeProvider);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var running = relay.ExecuteAsync(TimeSpan.FromMilliseconds(100), stop.Token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (!roundEnd.FirstRound.IsCompleted)
        {
            timeProvider.Advance(TimeSpan.FromMilliseconds(10));
            await Task.WhenAny(roundEnd.FirstRound, Task.Delay(TimeSpan.FromMilliseconds(5), timeout.Token));
        }

        await stop.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(running);
        (await roundEnd.FirstRound).ShouldBe(Now.AddMilliseconds(100));
    }

    private sealed class RelayingNoChain : IRelayedUnderlyings
    {
        public long Version => 0;

        public IReadOnlyList<string> CurrentOptionUnderlyings() => [];

        public IReadOnlyList<string> CurrentSpotUnderlyings() => [];

        public bool RelaysChain(string underlyingSymbol, DateOnly expiryDate) => false;

        public Task ChangedAfter(long version) => new TaskCompletionSource().Task;
    }

    private sealed class RecordingRoundEnd : IRelayRoundEnd
    {
        private readonly TaskCompletionSource<DateTimeOffset> firstRound = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<DateTimeOffset> FirstRound => firstRound.Task;

        public Task FinishRoundAsync(DateTimeOffset roundStartedAt, CancellationToken cancellationToken)
        {
            firstRound.TrySetResult(roundStartedAt);
            return Task.CompletedTask;
        }
    }
}
