using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;
using Quoting.Entities;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class DeskStressGrainTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan MeasureTimeout = TimeSpan.FromSeconds(20);
    private static readonly DateOnly Expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));

    private IQuoteBlotterGrain Desk => fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    private static ListedOption ListCall(string underlyingSymbol)
    {
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, Expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        return call;
    }

    private async Task<(DeskStressView Desk, UnderlyingStressView Underlying)> MeasuredAsync(string underlyingSymbol, Func<UnderlyingStressView, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(MeasureTimeout);
        while (true)
        {
            var view = await fixture.Cluster.GrainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).MeasureAsync();
            if (view.Underlyings.FirstOrDefault(underlying => underlying.UnderlyingSymbol == underlyingSymbol) is { } measured && isExpected(measured))
            {
                return (view, measured);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    private static decimal ProfitAndLossAt(DeskStressView desk, UnderlyingStressView underlying, double spotMove, double volatilityMove) =>
        underlying.ProfitAndLoss[(Array.IndexOf(desk.VolatilityMovesInPoints, volatilityMove) * desk.SpotMovesInPercent.Length) + Array.IndexOf(desk.SpotMovesInPercent, spotMove)];

    [Fact]
    public async Task A_short_call_and_its_hedge_are_revalued_by_the_engine_after_each_move()
    {
        const string underlyingSymbol = "STRESSED";
        var call = ListCall(underlyingSymbol);
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        DeskChainGreeks[] trade =
        [
            new(underlyingSymbol, Expiry, -300_000m, -700m, [new DeskHeldUnits(call.OptionId, -10m)]),
            new(underlyingSymbol, DateOnly.MaxValue, 300_000m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, 5m)]),
        ];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            var (desk, measured) = await MeasuredAsync(underlyingSymbol, underlying => underlying.EstimatedExpiries.Length == 0);

            ProfitAndLossAt(desk, measured, 0, 0).ShouldBe(0m);
            var crash = ProfitAndLossAt(desk, measured, -30, 0);
            var rally = ProfitAndLossAt(desk, measured, 30, 0);
            crash.ShouldBeInRange(-90_000m, 0m);
            rally.ShouldBeInRange(-90_000m, -40_000m);
            ProfitAndLossAt(desk, measured, 0, 25).ShouldBeInRange(-20_000m, -10_000m);
            ProfitAndLossAt(desk, measured, 0, -10).ShouldBeGreaterThan(0m);
            desk.DeskProfitAndLoss.Length.ShouldBe(desk.SpotMovesInPercent.Length * desk.VolatilityMovesInPoints.Length);

            var shocks = desk.Shocks.ShouldNotBeNull().Where(shock => shock.UnderlyingSymbol == underlyingSymbol).ToDictionary(shock => shock.InstrumentId, shock => shock.ChangesAfterEachMove);
            shocks.Keys.ShouldBe([call.OptionId, HeldUnits.Underlying], ignoreOrder: true);
            var fallOfThirtyPercent = (Array.IndexOf(desk.VolatilityMovesInPoints, 0) * desk.SpotMovesInPercent.Length) + Array.IndexOf(desk.SpotMovesInPercent, -30);
            shocks[HeldUnits.Underlying][fallOfThirtyPercent].ShouldBe(-18_000, 1e-6);
            crash.ShouldBe((-10m * (decimal)shocks[call.OptionId][fallOfThirtyPercent]) - 90_000m, 0.01m);
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }
    }

    [Fact]
    public async Task A_chain_whose_units_are_unknown_or_that_no_venue_prices_is_estimated_from_its_greeks()
    {
        const string underlyingSymbol = "STRESSUNPRICED";
        var call = ListCall(underlyingSymbol);
        var later = Expiry.AddDays(30);
        DeskChainGreeks[] trade =
        [
            new(underlyingSymbol, Expiry, 10_000m, 100m, [new DeskHeldUnits(call.OptionId, 1m)]),
            new(underlyingSymbol, later, 20_000m, 10m),
        ];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            var (desk, measured) = await MeasuredAsync(underlyingSymbol, underlying => underlying.EstimatedExpiries.Length == 2);

            measured.EstimatedExpiries.ShouldBe([Expiry, later]);
            ProfitAndLossAt(desk, measured, -30, 25).ShouldBe(-6_250m);
            measured.WorstMove.ShouldBe(0);
            measured.ProfitAndLoss[0].ShouldBe(measured.ProfitAndLoss.Min());
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }
    }

    [Fact]
    public async Task A_short_call_is_hedged_by_the_quoted_call_that_leaves_the_smallest_loss()
    {
        const string underlyingSymbol = "STRESSHEDGED";
        var sold = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        var quoted = new ListedOption(Guid.NewGuid(), OptionRight.Call, 66_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        var unquoted = new ListedOption(Guid.NewGuid(), OptionRight.Call, 63_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, Expiry), [sold, unquoted, quoted], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        var now = TestClock.Current.GetUtcNow();
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, now);
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(underlyingSymbol, Expiry));
        using var watching = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watching.CancelAfter(MeasureTimeout);
        await using var watcher = chain.WatchTheoreticalValuesAsync(watching.Token).GetAsyncEnumerator(watching.Token);
        (await watcher.MoveNextAsync()).ShouldBeTrue();
        await chain.QuoteMarketAsync(new OptionChainMarketQuotes("deribit", now, [new OptionMarketQuoteLine(66_000, OptionRightCode.Call, 1_500, 1_520, 0.55, 8.5, 8.5, now, "C66")]));
        while (watcher.Current.Values.LineAt(watcher.Current.Values.IndexOf(quoted.OptionId)).BidAmount is not 8.5)
        {
            (await watcher.MoveNextAsync()).ShouldBeTrue();
        }

        DeskChainGreeks[] trade =
        [
            new(underlyingSymbol, Expiry, -300_000m, -700m, [new DeskHeldUnits(sold.OptionId, -10m)]),
            new(underlyingSymbol, DateOnly.MaxValue, 60_000m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, 1m)]),
        ];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            await MeasuredAsync(underlyingSymbol, underlying => underlying.EstimatedExpiries.Length == 0);

            var hedges = (await fixture.Cluster.GrainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).ProposeHedgesAsync(underlyingSymbol)).ShouldNotBeNull();

            hedges.DeltaOnly.UnderlyingUnits.ShouldBe(4m);
            hedges.UnderlyingOnly.WorstLoss.ShouldBeLessThan(hedges.DeltaOnly.WorstLoss);
            hedges.UnderlyingOnly.WorstLoss.ShouldBeLessThan(hedges.WorstLoss);
            var withTheCall = hedges.WithAnOption.ShouldHaveSingleItem();
            withTheCall.Option.ShouldBe(new HedgingOptionLine(quoted.OptionId, Expiry, 66_000m, "Call"));
            (withTheCall.OptionContracts, withTheCall.Cost).ShouldBe((8m, 80m));
            (withTheCall.WorstLoss + withTheCall.Cost).ShouldBeLessThan(hedges.UnderlyingOnly.WorstLoss);
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }
    }

    [Fact]
    public async Task Calls_the_desk_holds_are_sold_up_to_what_the_market_bids_for()
    {
        const string underlyingSymbol = "STRESSRESOLD";
        var held = ListCall(underlyingSymbol);
        var now = TestClock.Current.GetUtcNow();
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, now);
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(underlyingSymbol, Expiry));
        using var watching = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watching.CancelAfter(MeasureTimeout);
        await using var watcher = chain.WatchTheoreticalValuesAsync(watching.Token).GetAsyncEnumerator(watching.Token);
        (await watcher.MoveNextAsync()).ShouldBeTrue();
        await chain.QuoteMarketAsync(new OptionChainMarketQuotes("deribit", now, [new OptionMarketQuoteLine(60_000, OptionRightCode.Call, 3_800, 3_820, 0.55, 8.5, 8.5, now, "C60")]));
        while (watcher.Current.Values.LineAt(watcher.Current.Values.IndexOf(held.OptionId)).BidAmount is not 8.5)
        {
            (await watcher.MoveNextAsync()).ShouldBeTrue();
        }

        DeskChainGreeks[] trade = [new(underlyingSymbol, Expiry, 360_000m, 700m, [new DeskHeldUnits(held.OptionId, 10m), new DeskHeldUnits(HeldUnits.Underlying, 1m)])];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            await MeasuredAsync(underlyingSymbol, underlying => underlying.EstimatedExpiries.Length == 0);
            var hedges = (await fixture.Cluster.GrainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).ProposeHedgesAsync(underlyingSymbol)).ShouldNotBeNull();

            var resold = hedges.WithAnOption.ShouldHaveSingleItem();
            resold.Option.ShouldNotBeNull().OptionId.ShouldBe(held.OptionId);
            resold.OptionContracts.ShouldBe(-8m);
            resold.WorstLoss.ShouldBeLessThan(hedges.UnderlyingOnly.WorstLoss);
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }
    }

    [Fact]
    public async Task Nothing_is_proposed_for_an_underlying_the_desk_does_not_hold() =>
        (await fixture.Cluster.GrainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).ProposeHedgesAsync("STRESSUNHELD")).ShouldBeNull();

    [Fact]
    public async Task A_measure_serves_everyone_until_it_is_old_and_is_then_taken_again()
    {
        var stress = fixture.Cluster.GrainFactory.GetGrain<IDeskStressGrain>("measured-apart");
        var first = await stress.MeasureAsync();
        var readTogether = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => stress.MeasureAsync()));
        readTogether.Select(view => view.MeasuredAt).Distinct().Count().ShouldBeLessThan(5);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(MeasureTimeout);
        var (latest, wasServedAgain, wasTakenAgain) = (first.MeasuredAt, false, false);
        while (!wasTakenAgain)
        {
            var measuredAt = (await stress.MeasureAsync()).MeasuredAt;
            wasTakenAgain = wasServedAgain && measuredAt != latest;
            wasServedAgain |= measuredAt == latest;
            latest = measuredAt;
            await Task.Delay(TimeSpan.FromMilliseconds(1), timeout.Token);
        }
    }

    [Fact]
    public async Task The_desk_holds_its_hedges_and_options_after_a_restart_but_no_expired_option()
    {
        const string underlyingSymbol = "STRESSRESTARTED";
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>("restarted-apart");
        var (held, expired) = (Guid.NewGuid(), Guid.NewGuid());
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        (await desk.HedgeAsync(underlyingSymbol, "Buy", 2m, "ada")).IsExecuted.ShouldBeTrue();
        (await desk.ReserveExposureAsync(
        [
            new(underlyingSymbol, Expiry, 1_000m, 1m, [new DeskHeldUnits(held, 3m)]),
            new(underlyingSymbol, Expiry.AddDays(-60), 1_000m, 1m, [new DeskHeldUnits(expired, 4m)]),
        ])).ShouldBeNull();

        await HoldsTheHedgeAndTheOptionAsync();
        await desk.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        await HoldsTheHedgeAndTheOptionAsync();

        async Task HoldsTheHedgeAndTheOptionAsync()
        {
            var holdings = await desk.DescribeHoldingsAsync();
            holdings.Select(chain => chain.ExpiryDate).ShouldBe([Expiry, DateOnly.MaxValue], ignoreOrder: true);
            holdings.SelectMany(chain => chain.HeldUnits ?? []).ShouldBe([new DeskHeldUnits(held, 3m), new DeskHeldUnits(HeldUnits.Underlying, 2m)], ignoreOrder: true);
        }
    }

    [Fact]
    public async Task The_desk_describes_the_units_it_holds_until_they_are_released()
    {
        const string underlyingSymbol = "STRESSHELD";
        var optionId = Guid.NewGuid();
        DeskChainGreeks[] trade = [new(underlyingSymbol, Expiry, 1_000m, 1m, [new DeskHeldUnits(optionId, 2m)])];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();

        var held = (await Desk.DescribeHoldingsAsync()).Single(chain => chain.UnderlyingSymbol == underlyingSymbol);
        (held.ExpiryDate, held.DollarDelta, held.VegaPerVolatilityPoint).ShouldBe((Expiry, 2_000m, 2m));
        held.HeldUnits.ShouldBe([new DeskHeldUnits(optionId, 4m)]);

        await Desk.ReleaseExposureAsync(trade);
        await Desk.ReleaseExposureAsync(trade);

        (await Desk.DescribeHoldingsAsync()).ShouldNotContain(chain => chain.UnderlyingSymbol == underlyingSymbol);
    }
}
