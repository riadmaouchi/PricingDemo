using Pricing.Contracts;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class HedgeOrderGrainTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);

    private async Task QuotedAsync(string underlyingSymbol, double price)
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol);
        var now = TestClock.Current.GetUtcNow();
        await underlying.QuoteVenueSpotAsync("kraken", price, now);
        await underlying.QuoteVenueSpotAsync("coinbase", price, now);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (await underlying.DescribeCompositeSpotAsync() is null)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private static HedgeOrderTerms TermsOf(string underlyingSymbol, string strategy, decimal units, TimeSpan duration) =>
        new(underlyingSymbol, "Sell", units, strategy, TestClock.Current.GetUtcNow(), TestClock.Current.GetUtcNow() + duration, null, "alice");

    private static async Task<HedgeOrderView> UntilAsync(IHedgeOrderGrain order, Func<HedgeOrderView, bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (true)
        {
            var view = await order.DescribeAsync();
            if (condition(view))
            {
                return view;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    [Fact]
    public async Task A_twap_hedge_is_worked_in_slices_on_the_desk_until_its_quantity_is_done_and_books_the_exposure_once()
    {
        await QuotedAsync("TWAPCOIN", 50_000);
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());

        var started = await order.StartAsync(TermsOf("TWAPCOIN", "Twap", 2m, TimeSpan.FromSeconds(1.5)));
        var done = await UntilAsync(order, view => view.State == "Done");

        try
        {
            started.State.ShouldBe("Working");
            started.ArrivalPrice.ShouldBe(50_000m);
            done.Filled.ShouldBe(2m);
            done.Slices.Sum(slice => slice.Units).ShouldBe(2m);
            done.Slices.Count.ShouldBeGreaterThan(1);
            done.AveragePrice.ShouldBe(50_000m);
            done.TimeWeightedPrice.ShouldBe(50_000m);
            (await desk.DescribeDeskAsync()).Exposure!.ShouldContain(new DeskUnderlyingExposure("TWAPCOIN", -100_000m, 0m));
            (await order.StartAsync(TermsOf("TWAPCOIN", "Twap", 5m, TimeSpan.FromSeconds(1)))).Filled.ShouldBe(2m);
        }
        finally
        {
            await desk.ReleaseExposureAsync([new DeskChainGreeks("TWAPCOIN", DateOnly.MaxValue, -100_000m, 0m)]);
        }
    }

    [Fact]
    public async Task A_paused_order_waits_a_resumed_one_goes_on_and_a_cancelled_one_stops_with_what_it_filled()
    {
        await QuotedAsync("PAUSECOIN", 40_000);
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());

        await order.StartAsync(TermsOf("PAUSECOIN", "Vwap", 1m, TimeSpan.FromSeconds(30)));
        await UntilAsync(order, view => view.Filled > 0m);
        var paused = await order.PauseAsync("bob");
        var resumed = await order.ResumeAsync("bob");
        var cancelled = await order.CancelAsync("bob");

        try
        {
            paused.State.ShouldBe("Paused");
            resumed.State.ShouldBe("Working");
            cancelled.State.ShouldBe("Cancelled");
            cancelled.Filled.ShouldBeLessThan(1m);
            (await order.ResumeAsync("bob")).State.ShouldBe("Cancelled");
        }
        finally
        {
            await desk.ReleaseExposureAsync([new DeskChainGreeks("PAUSECOIN", DateOnly.MaxValue, -(cancelled.Filled * 40_000m), 0m)]);
        }
    }

    [Fact]
    public async Task An_order_is_refused_as_pov_without_a_volume_feed_or_past_its_deadline_and_an_unknown_side_is_an_error()
    {
        var pov = await fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid())
            .StartAsync(TermsOf("BTC", "Pov", 1m, TimeSpan.FromMinutes(5)));
        var late = await fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid())
            .StartAsync(TermsOf("BTC", "Twap", 1m, TimeSpan.FromMinutes(5)) with { EndsAt = TestClock.Current.GetUtcNow().AddMinutes(-1), StartsAt = TestClock.Current.GetUtcNow().AddMinutes(-5) });

        (pov.State, pov.Refusal).ShouldBe(("Refused", "VolumeNotAvailable"));
        (late.State, late.Refusal).ShouldBe(("Refused", "DeadlinePassed"));
        await Should.ThrowAsync<ArgumentException>(() =>
            fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid()).StartAsync(TermsOf("BTC", "Twap", 1m, TimeSpan.FromMinutes(1)) with { Side = "Hold" }));
    }

    [Fact]
    public async Task A_slice_sent_twice_with_its_id_is_executed_once_and_the_hedges_the_desk_keeps_stay_latest_first()
    {
        await QuotedAsync("ONCECOIN", 30_000);
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var sliceId = Guid.NewGuid();

        var first = await desk.HedgeSliceAsync(sliceId, "ONCECOIN", "Buy", 1m, "alice");
        var again = await desk.HedgeSliceAsync(sliceId, "ONCECOIN", "Buy", 1m, "alice");

        var other = await desk.HedgeSliceAsync(Guid.NewGuid(), "ONCECOIN", "Sell", 1m, "alice");

        try
        {
            again.ShouldBe(first);
            other.IsExecuted.ShouldBeTrue();
            (await desk.DescribeDeskAsync()).Hedges!.Take(2).ShouldBe([other.Hedge!, first.Hedge!]);
            (await desk.DescribeDeskAsync()).Exposure!.ShouldNotContain(underlying => underlying.UnderlyingSymbol == "ONCECOIN");
        }
        finally
        {
            await desk.ReleaseExposureAsync([new DeskChainGreeks("ONCECOIN", DateOnly.MaxValue, 0m, 0m)]);
        }
    }

    [Fact]
    public async Task The_benchmark_of_a_hedge_is_the_time_weighted_price_of_the_recorded_market_and_its_own_samples_when_the_history_is_out_of_reach()
    {
        await QuotedAsync(RecordedMarketForTests.RecordedUnderlying, 50_000);
        await QuotedAsync(RecordedMarketForTests.UnreachableUnderlying, 50_000);
        var recorded = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var unreachable = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());

        await recorded.StartAsync(TermsOf(RecordedMarketForTests.RecordedUnderlying, "Twap", 1m, TimeSpan.FromMinutes(10)));
        await unreachable.StartAsync(TermsOf(RecordedMarketForTests.UnreachableUnderlying, "Twap", 1m, TimeSpan.FromMinutes(10)));
        var fromHistory = await UntilAsync(recorded, view => view.BenchmarkSource == "RecordedMarket");
        var fromSamples = await UntilAsync(unreachable, view => view.TimeWeightedPrice is not null);

        try
        {
            fromHistory.TimeWeightedPrice.ShouldBe(RecordedMarketForTests.RecordedTimeWeightedPrice);
            (fromSamples.BenchmarkSource, fromSamples.TimeWeightedPrice).ShouldBe(("OwnSamples", 50_000m));
        }
        finally
        {
            await recorded.CancelAsync("alice");
            await unreachable.CancelAsync("alice");
        }
    }
}
