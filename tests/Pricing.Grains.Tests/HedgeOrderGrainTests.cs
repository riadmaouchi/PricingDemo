using Microsoft.Extensions.DependencyInjection;
using Orleans.TestingHost;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Grains;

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
    public async Task A_vwap_order_keeps_the_volume_profile_it_started_with_when_its_grain_moves()
    {
        await QuotedAsync(RecordedMarketForTests.RecordedUnderlying, 50_000);
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var twap = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var unrecorded = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var later = TestClock.Current.GetUtcNow().AddHours(1);
        HedgeOrderTerms NotStartedYet(string underlying, string strategy) => TermsOf(underlying, strategy, 1m, TimeSpan.FromHours(2)) with { StartsAt = later };

        try
        {
            (await order.StartAsync(NotStartedYet(RecordedMarketForTests.RecordedUnderlying, "Vwap"))).FollowsVolumeProfile.ShouldBeTrue();
            (await twap.StartAsync(NotStartedYet(RecordedMarketForTests.RecordedUnderlying, "Twap"))).FollowsVolumeProfile.ShouldBeFalse();
            (await unrecorded.StartAsync(NotStartedYet("UNRECORDEDCOIN", "Vwap"))).FollowsVolumeProfile.ShouldBeFalse();
            await order.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
            (await order.DescribeAsync()).FollowsVolumeProfile.ShouldBeTrue();
        }
        finally
        {
            await Task.WhenAll(new[] { order, twap, unrecorded }.Select(started => started.CancelAsync("alice")));
        }
    }

    [Fact]
    public async Task An_order_is_refused_as_pov_without_a_volume_feed_or_past_its_deadline_and_an_unknown_side_is_an_error()
    {
        var pov = await fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid())
            .StartAsync(TermsOf("POVWITHOUTTRADES", "Pov", 1m, TimeSpan.FromMinutes(5)) with { ParticipationRate = 0.1m });
        var late = await fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid())
            .StartAsync(TermsOf("BTC", "Twap", 1m, TimeSpan.FromMinutes(5)) with { EndsAt = TestClock.Current.GetUtcNow().AddMinutes(-1), StartsAt = TestClock.Current.GetUtcNow().AddMinutes(-5) });

        (pov.State, pov.Refusal).ShouldBe(("Refused", "VolumeNotAvailable"));
        (late.State, late.Refusal).ShouldBe(("Refused", "DeadlinePassed"));
        var unknownSide = await Should.ThrowAsync<ArgumentException>(() =>
            fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid()).StartAsync(TermsOf("BTC", "Twap", 1m, TimeSpan.FromMinutes(1)) with { Side = "Hold" }));
        unknownSide.Message.ShouldContain("Side Hold or strategy Twap is unknown.");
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

    [Fact]
    public async Task A_paused_order_comes_back_paused_after_its_grain_was_deactivated_and_resumes_from_where_it_was()
    {
        await QuotedAsync("PAUSEDHEDGE", 50_000);
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var terms = TermsOf("PAUSEDHEDGE", "Twap", 1m, TimeSpan.FromMinutes(10));
        await order.StartAsync(terms);
        var paused = await order.PauseAsync("alice");

        await order.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        var restored = await order.DescribeAsync();

        try
        {
            (restored.State, restored.Terms, restored.ArrivalPrice, restored.Filled).ShouldBe(("Paused", terms, 50_000m, paused.Filled));
            (await order.ResumeAsync("alice")).State.ShouldBe("Working");
            (await order.PauseAsync("bob")).State.ShouldBe("Paused");
        }
        finally
        {
            (await order.CancelAsync("alice")).State.ShouldBe("Cancelled");
        }

        (await order.ResumeAsync("alice")).State.ShouldBe("Cancelled");
    }

    [Fact]
    public async Task A_working_order_reactivated_midway_and_one_paused_then_resumed_both_slice_to_the_end()
    {
        await QuotedAsync("RESUMEDHEDGE", 50_000);
        var reactivated = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var resumed = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        await reactivated.StartAsync(TermsOf("RESUMEDHEDGE", "Twap", 1m, TimeSpan.FromSeconds(1)));
        await resumed.StartAsync(TermsOf("RESUMEDHEDGE", "Twap", 1m, TimeSpan.FromSeconds(1)));

        await reactivated.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        await resumed.PauseAsync("alice");
        await resumed.ResumeAsync("alice");

        (await UntilAsync(reactivated, view => view.State == "Done")).Filled.ShouldBe(1m);
        (await UntilAsync(resumed, view => view.State == "Done")).Filled.ShouldBe(1m);
        await fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).ReleaseExposureAsync([new DeskChainGreeks("RESUMEDHEDGE", DateOnly.MaxValue, -100_000m, 0m)]);
    }

    [Theory]
    [InlineData("sell", "Twap")]
    [InlineData("Sell", "twap")]
    public async Task A_side_or_a_strategy_spelled_otherwise_than_the_contract_is_refused(string side, string strategy)
    {
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());

        await Should.ThrowAsync<ArgumentException>(() => order.StartAsync(TermsOf("CASECOIN", strategy, 1m, TimeSpan.FromMinutes(1)) with { Side = side }));
    }

    [Fact]
    public async Task A_started_order_is_listed_by_the_desk_and_says_what_the_trader_may_do_with_it_now()
    {
        await QuotedAsync("LISTEDCOIN", 50_000);
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var orderId = Guid.NewGuid();
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(orderId);

        var started = await order.StartAsync(TermsOf("LISTEDCOIN", "Twap", 2m, TimeSpan.FromHours(1)));
        var paused = await order.PauseAsync("alice");
        var cancelled = await order.CancelAsync("alice");

        (await desk.DescribeHedgeOrdersAsync()).ShouldContain(orderId);
        started.Actions.ShouldBe(["Pause", "Cancel"]);
        paused.Actions.ShouldBe(["Resume", "Cancel"]);
        cancelled.Actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_order_is_not_listed_by_the_desk()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var orderId = Guid.NewGuid();

        var refused = await fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(orderId).StartAsync(TermsOf("REFUSEDCOIN", "Twap", 0m, TimeSpan.FromHours(1)));

        refused.State.ShouldBe("Refused");
        refused.Actions.ShouldBeEmpty();
        (await desk.DescribeHedgeOrdersAsync()).ShouldNotContain(orderId);
    }

    [Fact]
    public async Task The_desk_lists_its_latest_hedge_orders_newest_first_each_once()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var orderIds = Enumerable.Range(0, QuoteBlotterGrain.KeptHedgeOrders + 1).Select(_ => Guid.NewGuid()).ToArray();

        foreach (var orderId in orderIds)
        {
            await desk.FollowHedgeOrderAsync(orderId);
        }

        await desk.FollowHedgeOrderAsync(orderIds[^1]);

        var listed = await desk.DescribeHedgeOrdersAsync();
        listed.Count.ShouldBe(QuoteBlotterGrain.KeptHedgeOrders);
        listed[0].ShouldBe(orderIds[^1]);
        listed.ShouldNotContain(orderIds[0]);
        listed.Distinct().Count().ShouldBe(listed.Count);
    }

    [Fact]
    public async Task An_order_never_started_describes_nothing_to_hedge_and_allows_nothing()
    {
        var view = await fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid()).DescribeAsync();

        (view.Terms, view.State, view.Filled, view.AveragePrice, view.Refusal, view.BenchmarkSource).ShouldBe((null, "Working", 0m, null, null, "OwnSamples"));
        view.Slices.ShouldBeEmpty();
        view.Actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_order_stays_refused_with_its_reason_once_reactivated_and_cannot_be_started_again()
    {
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var terms = TermsOf("REFUSEDAGAIN", "Twap", 0m, TimeSpan.FromHours(1));
        await order.StartAsync(terms);

        await order.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        var restored = await order.DescribeAsync();
        var startedAgain = await order.StartAsync(terms with { Units = 1m });

        (restored.State, restored.Refusal, restored.Terms).ShouldBe(("Refused", "NothingToHedge", terms));
        (startedAgain.State, startedAgain.Terms).ShouldBe(("Refused", terms));
    }

    [Fact]
    public async Task A_working_order_is_reminded_until_it_is_cancelled()
    {
        await QuotedAsync("REMINDEDHEDGE", 50_000);
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());

        await order.StartAsync(TermsOf("REMINDEDHEDGE", "Twap", 1m, TimeSpan.FromHours(1)));
        var remindedWhileWorking = await IsRemindedAsync(order);
        await order.CancelAsync("alice");

        remindedWhileWorking.ShouldBeTrue();
        (await IsRemindedAsync(order)).ShouldBeFalse();
    }

    private async Task<bool> IsRemindedAsync(IHedgeOrderGrain order)
    {
        var silo = fixture.Cluster.Primary.ShouldBeOfType<InProcessSiloHandle>();
        var reminders = await silo.SiloHost.Services.GetRequiredService<IReminderTable>().ReadRows(order.GetGrainId());
        return reminders.Reminders.Any(reminder => reminder.ReminderName == HedgeOrderGrain.SlicesReminder);
    }

    [Fact]
    public async Task A_pov_order_takes_its_share_of_the_volume_the_venues_traded_since_its_last_slice()
    {
        await QuotedAsync("POVCOIN", 50_000);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("POVCOIN");
        var second = DateTimeOffset.FromUnixTimeSeconds(TestClock.Current.GetUtcNow().ToUnixTimeSeconds() - 2);
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("binance", second, 4, 50_000, 50_000, 50_000, 3));
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("coinbase", second, 6, 50_000, 50_000, 50_000, 2));
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());

        var started = await order.StartAsync(TermsOf("POVCOIN", "Pov", 5m, TimeSpan.FromMinutes(10)) with { StartsAt = second.AddSeconds(-1), ParticipationRate = 0.2m });
        var firstSlice = await UntilAsync(order, view => view.Filled > 0m);
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("binance", second.AddSeconds(1), 5, 50_000, 50_000, 50_000, 1));
        var secondSlice = await UntilAsync(order, view => view.Filled > 2m);

        try
        {
            started.State.ShouldBe("Working");
            firstSlice.Filled.ShouldBe(2m);
            secondSlice.Filled.ShouldBe(3m);
            secondSlice.Slices.Select(slice => slice.Units).ShouldBe([2m, 1m]);
        }
        finally
        {
            await order.CancelAsync("alice");
            await fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).ReleaseExposureAsync([new DeskChainGreeks("POVCOIN", DateOnly.MaxValue, -150_000m, 0m)]);
        }
    }

    [Fact]
    public async Task A_pov_order_takes_no_share_of_what_the_venues_trade_from_its_deadline_on()
    {
        await QuotedAsync("POVDEADLINECOIN", 50_000);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("POVDEADLINECOIN");
        var second = DateTimeOffset.FromUnixTimeSeconds(TestClock.Current.GetUtcNow().ToUnixTimeSeconds() - 2);
        var deadline = second.AddMinutes(1);
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("binance", second, 10, 50_000, 50_000, 50_000, 3));
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("binance", deadline, 100, 50_000, 50_000, 50_000, 9));
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());

        await order.StartAsync(TermsOf("POVDEADLINECOIN", "Pov", 50m, TimeSpan.FromMinutes(1)) with { StartsAt = second, EndsAt = deadline, ParticipationRate = 0.1m });
        var sliced = await UntilAsync(order, view => view.Filled > 0m);

        try
        {
            sliced.Slices.Select(slice => slice.Units).ShouldBe([1m]);
        }
        finally
        {
            var cancelled = await order.CancelAsync("alice");
            await fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).ReleaseExposureAsync([new DeskChainGreeks("POVDEADLINECOIN", DateOnly.MaxValue, -(cancelled.Filled * 50_000m), 0m)]);
        }
    }

    [Fact]
    public async Task A_pov_order_resumed_takes_no_share_of_what_the_venues_traded_while_it_was_paused()
    {
        await QuotedAsync("POVPAUSECOIN", 50_000);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("POVPAUSECOIN");
        var second = DateTimeOffset.FromUnixTimeSeconds(TestClock.Current.GetUtcNow().ToUnixTimeSeconds() - 3);
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("binance", second, 10, 50_000, 50_000, 50_000, 3));
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        await order.StartAsync(TermsOf("POVPAUSECOIN", "Pov", 50m, TimeSpan.FromMinutes(10)) with { StartsAt = second, ParticipationRate = 0.1m });
        await UntilAsync(order, view => view.Filled > 0m);

        await order.PauseAsync("alice");
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("binance", second.AddSeconds(1), 100, 50_000, 50_000, 50_000, 9));
        await order.ResumeAsync("alice");
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("binance", TestClock.Current.GetUtcNow(), 5, 50_000, 50_000, 50_000, 1));
        var afterTheResume = await UntilAsync(order, view => view.Slices.Count > 1);

        try
        {
            afterTheResume.Slices.Select(slice => slice.Units).ShouldBe([1m, 0.5m]);
        }
        finally
        {
            var cancelled = await order.CancelAsync("alice");
            await fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).ReleaseExposureAsync([new DeskChainGreeks("POVPAUSECOIN", DateOnly.MaxValue, -(cancelled.Filled * 50_000m), 0m)]);
        }
    }

    [Fact]
    public async Task A_pov_order_without_a_participation_rate_in_range_is_refused()
    {
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());

        var refused = await order.StartAsync(TermsOf("POVRATECOIN", "Pov", 1m, TimeSpan.FromMinutes(5)) with { ParticipationRate = 0.6m });

        (refused.State, refused.Refusal).ShouldBe(("Refused", "ParticipationRateOutOfRange"));
    }

    [Fact]
    public async Task A_resting_iceberg_fills_at_its_limit_on_the_venues_it_was_split_over_and_comes_back_with_what_it_showed()
    {
        await QuotedAsync("RESTCOIN", 50_000);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("RESTCOIN");
        var rested = DateTimeOffset.FromUnixTimeSeconds(TestClock.Current.GetUtcNow().ToUnixTimeSeconds() - 20);
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("kraken", rested.AddSeconds(-1), 9, 49_000, 49_000, 49_000, 1));
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("coinbase", rested.AddSeconds(-1), 3, 49_000, 49_000, 49_000, 1));
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("elsewhere", rested.AddSeconds(-1), 90, 49_000, 49_000, 49_000, 1));
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("kraken", rested.AddSeconds(1), 5, 49_900, 50_000, 49_950, 3));
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("kraken", rested.AddSeconds(2), 10, 49_800, 50_000, 49_900, 4));
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("coinbase", rested.AddSeconds(3), 0.4, 49_850, 49_950, 49_900, 1));
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var terms = TermsOf("RESTCOIN", "Resting", 3m, TimeSpan.FromMinutes(10)) with { Side = "Buy", LimitPrice = 49_900m, ShownSize = 1m, StartsAt = rested };

        var started = await order.StartAsync(terms);
        var filled = await UntilAsync(order, view => view.Filled > 0m);
        await order.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("kraken", DateTimeOffset.FromUnixTimeSeconds(TestClock.Current.GetUtcNow().ToUnixTimeSeconds()), 10, 49_000, 49_100, 49_050, 2));
        var filledAgain = await UntilAsync(order, view => view.Slices.Count > 1);

        try
        {
            started.State.ShouldBe("Working");
            (filled.Filled, filled.AveragePrice).ShouldBe((1m, 49_900m));
            filled.Slices.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
                slice => slice.Shares.ShouldBe([new HedgeVenueShare("Kraken", 0.75m, 49_900m, 149.7m), new HedgeVenueShare("Coinbase", 0.25m, 49_900m, 49.9m)]),
                slice => slice.Fees.ShouldBe(199.6m));
            filledAgain.Slices[1].Shares.ShouldHaveSingleItem().Venue.ShouldBe("Kraken");
        }
        finally
        {
            var cancelled = await order.CancelAsync("alice");
            await fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).ReleaseExposureAsync([new DeskChainGreeks("RESTCOIN", DateOnly.MaxValue, cancelled.Filled * 49_900m, 0m)]);
        }
    }

    [Fact]
    public async Task A_resting_order_that_would_cross_the_market_is_refused()
    {
        await QuotedAsync("RESTCROSSCOIN", 50_000);
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("RESTCROSSCOIN").RecordVenueTradedSecondAsync(new TradedSecondReading("kraken", TestClock.Current.GetUtcNow().AddSeconds(-3), 1, 50_000, 50_000, 50_000, 1));

        var refused = await fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid())
            .StartAsync(TermsOf("RESTCROSSCOIN", "Resting", 1m, TimeSpan.FromMinutes(5)) with { Side = "Buy", LimitPrice = 50_100m });

        (refused.State, refused.Refusal).ShouldBe(("Refused", "LimitCrossesTheMarket"));
    }
}
