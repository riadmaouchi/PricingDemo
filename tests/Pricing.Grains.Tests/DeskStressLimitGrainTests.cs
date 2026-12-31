using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;
using Quoting.Entities;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class DeskStressLimitGrainTests(PricingClusterFixture fixture) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await fixture.FlattenTheDeskAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(20);
    private static readonly DateOnly Expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));

    private IQuoteBlotterGrain Desk => fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    private static async Task<decimal> WorstLossOnceAsync(Func<decimal, bool> isExpected, Func<Task<decimal>> read)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(LongestWait);
        while (true)
        {
            var worstLoss = await read();
            if (isExpected(worstLoss))
            {
                return worstLoss;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private async Task<decimal> WorstLossAsync() => (await Desk.DescribeDeskAsync()).WorstStressLoss;

    private static DeskChainGreeks LosingEverywhere(string underlyingSymbol, decimal units, double changePerUnit, decimal dollarDelta = 0m)
    {
        var changes = new double[StressGrid.Default.ListMoves().Count];
        Array.Fill(changes, changePerUnit);
        return new DeskChainGreeks(underlyingSymbol, Expiry, dollarDelta, 0m, [new DeskHeldUnits(Guid.NewGuid(), units, changes)]);
    }

    [Fact]
    public async Task The_worst_loss_of_the_desk_follows_what_the_engine_measures_and_forgets_what_the_desk_no_longer_holds()
    {
        const string underlyingSymbol = "STRESSLEARNT";
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, Expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var before = await WorstLossAsync();
        DeskChainGreeks[] soldWithoutGreeks = [new(underlyingSymbol, Expiry, 0m, 0m, [new DeskHeldUnits(call.OptionId, -10m)])];
        (await Desk.ReserveExposureAsync(soldWithoutGreeks)).ShouldBeNull();
        try
        {
            (await WorstLossOnceAsync(loss => loss > before + 100_000m, WorstLossAsync)).ShouldBeLessThan(before + 200_000m);
        }
        finally
        {
            await Desk.ReleaseExposureAsync(soldWithoutGreeks);
        }

        await WorstLossOnceAsync(loss => loss <= before, async () =>
        {
            await Desk.ReserveExposureAsync(soldWithoutGreeks);
            var worstLoss = await WorstLossAsync();
            await Desk.ReleaseExposureAsync(soldWithoutGreeks);
            return worstLoss;
        });
    }

    [Fact]
    public async Task A_trade_twice_too_large_for_the_worst_loss_is_refused_and_offered_in_half()
    {
        var desk = await Desk.DescribeDeskAsync();
        var trade = new[] { LosingEverywhere("STRESSHALVED", 2 * (desk.MaximumStressLoss - desk.WorstStressLoss), -1) };

        (await Desk.AcceptableExposureShareAsync(trade)).ShouldBeInRange(0.45m, 0.55m);
        (await Desk.ReserveExposureAsync(trade)).ShouldBe("StressLossTooLarge");

        (await Desk.DescribeHoldingsAsync()).ShouldNotContain(chain => chain.UnderlyingSymbol == "STRESSHALVED");
    }

    [Fact]
    public async Task The_risk_of_the_desk_is_told_before_and_after_a_trade_without_booking_it()
    {
        double[] losingEitherWay = [.. StressGrid.Default.ListMoves().Select(move => -Math.Abs(move.SpotMoveInPercent))];
        double[] winningEitherWay = [.. losingEitherWay.Select(change => -change)];
        DeskChainGreeks[] held = [new("RISKBEFORE", Expiry, 0m, 0m, [new DeskHeldUnits(Guid.NewGuid(), 100m, losingEitherWay)])];
        DeskChainGreeks[] reducing = [new("RISKBEFORE", Expiry, 0m, 0m, [new DeskHeldUnits(Guid.NewGuid(), 60m, winningEitherWay)])];
        DeskChainGreeks[] tooLarge = [LosingEverywhere("RISKBEFORE", 6_000_000m, -1)];
        (await Desk.ReserveExposureAsync(held)).ShouldBeNull();
        try
        {
            (await Desk.DescribeRiskAfterAsync("RISKBEFORE", reducing)).ShouldBe(new RiskAfterTrade(new BookRiskLine(3_000m, -500m), new BookRiskLine(1_200m, -200m), false, null));
            (await Desk.DescribeRiskAfterAsync("RISKBEFORE", tooLarge)).Refusal.ShouldBe("StressLossTooLarge");
            (await Desk.DescribeRiskAfterAsync("RISKBEFORE", [new("RISKBEFORE", Expiry, 10_000m, 0m)])).IsEstimated.ShouldBeTrue();

            (await Desk.DescribeHoldingsAsync()).ShouldHaveSingleItem().HeldUnits.ShouldNotBeNull().ShouldHaveSingleItem().Units.ShouldBe(100m);
        }
        finally
        {
            await Desk.ReleaseExposureAsync(held);
        }
    }

    [Fact]
    public async Task The_desk_names_the_near_expiry_that_loses_the_most_once_hedged()
    {
        await fixture.FlattenTheDeskAsync();
        var tomorrow = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(1));
        double[] losingEitherWay = [.. StressGrid.Default.ListMoves().Select(move => -Math.Abs(move.SpotMoveInPercent))];
        DeskChainGreeks[] trade =
        [
            new("NEAREXPIRY", tomorrow, 0m, 0m, [new DeskHeldUnits(Guid.NewGuid(), 300m, losingEitherWay)]),
            new("NEAREXPIRY", tomorrow.AddDays(30), 0m, 0m, [new DeskHeldUnits(Guid.NewGuid(), 900m, losingEitherWay)]),
        ];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            var status = await Desk.DescribeDeskAsync();

            status.LargestNearExpiryLoss.ShouldBe(new DeskNearExpiryLoss("NEAREXPIRY", tomorrow, 1_500m));
            status.NearExpiryLossToWarnAt.ShouldBe(100_000m);
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }

        (await Desk.DescribeDeskAsync()).LargestNearExpiryLoss.ShouldBeNull();
    }

    [Fact]
    public async Task A_trade_that_loses_nothing_is_still_refused_beyond_the_delta_limit()
    {
        var limit = DeskGreekLimits.Default.MaximumNetDollarDeltaPerUnderlying;
        var trade = new[] { LosingEverywhere("STRESSDELTA", 1m, 0, 4 * limit) };

        (await Desk.ReserveExposureAsync(trade)).ShouldBe("NetDeltaTooLarge");
        (await Desk.AcceptableExposureShareAsync(trade)).ShouldBe(0.25m);
    }
}
