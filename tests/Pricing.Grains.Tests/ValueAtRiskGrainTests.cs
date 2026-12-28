using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;
using Quoting.Entities;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class ValueAtRiskGrainTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan MeasureTimeout = TimeSpan.FromSeconds(20);
    private static readonly DateOnly FirstDay = new(2024, 1, 1);
    private static readonly DateOnly Expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
    private static readonly double[] ThreeFallsAmongQuietDays = [-20, -10, -5, .. Enumerable.Repeat(0d, 297)];

    private IQuoteBlotterGrain Desk => fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    private async Task<ValueAtRiskView> MeasuredAsync(Func<ValueAtRiskView, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(MeasureTimeout);
        while (true)
        {
            var view = await fixture.Cluster.GrainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).MeasureValueAtRiskAsync();
            if (isExpected(view))
            {
                return view;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private Task QuoteSpotAsync(string underlyingSymbol) =>
        fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());

    [Fact]
    public async Task A_hedge_loses_what_the_worst_days_of_its_underlying_would_have_cost_and_the_unknown_underlying_is_named()
    {
        const string underlyingSymbol = "VARHELD";
        const string withoutHistory = "VARUNKNOWN";
        await fixture.FlattenTheDeskAsync();
        MarketDaysForTests.Shared.Record(underlyingSymbol, FirstDay, ThreeFallsAmongQuietDays);
        await QuoteSpotAsync(underlyingSymbol);
        DeskChainGreeks[] trade =
        [
            new(underlyingSymbol, DateOnly.MaxValue, 120_000m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, 2m)]),
            new(withoutHistory, DateOnly.MaxValue, 1_000m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, 1m)]),
        ];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            var view = await MeasuredAsync(measured => measured.CoveredUnderlyings.Contains(underlyingSymbol) && measured.EstimatedUnderlyings.Length == 0);

            view.UnderlyingsWithoutHistory.ShouldContain(withoutHistory);
            var losses = view.Losses.ShouldNotBeNull();
            (losses.Days, losses.FirstDay, losses.LastDay).ShouldBe((300, FirstDay.AddDays(1), FirstDay.AddDays(300)));
            (losses.At95Percent, losses.At99Percent, losses.ExpectedShortfall).ShouldBe((0m, 6_000m, 14_000m));
            losses.WorstDays.ShouldBe([new DayOfLossLine(FirstDay.AddDays(1), -24_000m), new DayOfLossLine(FirstDay.AddDays(2), -12_000m), new DayOfLossLine(FirstDay.AddDays(3), -6_000m)]);

            await MeasuredAsync(_ => MarketDaysForTests.Shared.ReadingsOf(withoutHistory) >= 5);
            MarketDaysForTests.Shared.ReadingsOf(underlyingSymbol).ShouldBeLessThan(MarketDaysForTests.Shared.ReadingsOf(withoutHistory));

            MarketDaysForTests.Shared.Record(underlyingSymbol, FirstDay, [.. ThreeFallsAmongQuietDays, -30]);
            (await MeasuredAsync(measured => measured.Losses?.Days == 301)).Losses.ShouldNotBeNull().WorstDays[0].ShouldBe(new DayOfLossLine(FirstDay.AddDays(301), -36_000m));
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }
    }

    [Fact]
    public async Task Two_underlyings_that_fall_on_the_same_day_lose_together_and_are_named_in_order()
    {
        const string first = "VARALPHA";
        const string second = "VARBETA";
        await fixture.FlattenTheDeskAsync();
        MarketDaysForTests.Shared.Record(first, FirstDay, [-10, 0, .. Enumerable.Repeat(0d, 298)]);
        MarketDaysForTests.Shared.Record(second, FirstDay, [-20, -5, .. Enumerable.Repeat(0d, 298)]);
        await QuoteSpotAsync(first);
        await QuoteSpotAsync(second);
        DeskChainGreeks[] trade = [.. ((string[])[second, first]).Select(symbol => new DeskChainGreeks(symbol, DateOnly.MaxValue, 60_000m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, 1m)]))];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            var view = await MeasuredAsync(measured => measured.CoveredUnderlyings.Contains(first) && measured.CoveredUnderlyings.Contains(second) && measured.EstimatedUnderlyings.Length == 0);

            view.CoveredUnderlyings.ShouldBe([first, second]);
            view.Losses.ShouldNotBeNull().WorstDays.ShouldBe([new DayOfLossLine(FirstDay.AddDays(1), -18_000m), new DayOfLossLine(FirstDay.AddDays(2), -3_000m)]);
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }
    }

    [Fact]
    public async Task A_short_call_is_revalued_by_the_engine_on_each_day_and_loses_on_the_rallies()
    {
        const string underlyingSymbol = "VAROPTION";
        await fixture.FlattenTheDeskAsync();
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, Expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        MarketDaysForTests.Shared.Record(underlyingSymbol, FirstDay, [-20, 20, .. Enumerable.Repeat(0d, 298)]);
        await QuoteSpotAsync(underlyingSymbol);
        DeskChainGreeks[] trade = [new(underlyingSymbol, Expiry, -300_000m, -700m, [new DeskHeldUnits(call.OptionId, -10m)])];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            var view = await MeasuredAsync(measured => measured.CoveredUnderlyings.Contains(underlyingSymbol) && measured.EstimatedUnderlyings.Length == 0);

            var worst = view.Losses.ShouldNotBeNull().WorstDays.ShouldHaveSingleItem();
            worst.Day.ShouldBe(FirstDay.AddDays(2));
            worst.ProfitAndLoss.ShouldBeInRange(-120_000m, -60_000m);
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }
    }

    [Fact]
    public async Task The_past_crises_are_replayed_on_the_book_even_without_a_history_and_leave_its_worst_days_alone()
    {
        const string withoutCrisis = "VARNOCRISIS";
        await fixture.FlattenTheDeskAsync();
        MarketDaysForTests.Shared.Record("ETH", FirstDay, ThreeFallsAmongQuietDays);
        await QuoteSpotAsync("BTC");
        await QuoteSpotAsync("ETH");
        await QuoteSpotAsync(withoutCrisis);
        DeskChainGreeks[] trade = [.. ((string[])["ETH", "BTC", withoutCrisis]).Select(symbol => new DeskChainGreeks(symbol, DateOnly.MaxValue, 60_000m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, 1m)]))];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            var view = await MeasuredAsync(measured => measured.Crises?.Underlyings.Length == 2 && measured.CoveredUnderlyings.Contains("ETH") && measured.EstimatedUnderlyings.Length == 0);

            view.UnderlyingsWithoutHistory.ShouldBe(["BTC", withoutCrisis]);
            view.Losses.ShouldNotBeNull().WorstDays[0].ShouldBe(new DayOfLossLine(FirstDay.AddDays(1), -12_000m));
            var crises = view.Crises.ShouldNotBeNull();
            crises.Underlyings.ShouldBe(["BTC", "ETH"]);
            crises.Lines.Select(line => (line.Name, line.FirstDay, line.LastDay)).ShouldBe(((int[])[1, 0, 2]).Select(index => (PastCrises.All[index].Name, PastCrises.All[index].FirstDay, PastCrises.All[index].LastDay)));
            foreach (var line in crises.Lines)
            {
                var crisis = PastCrises.All.Select(known => known.Name).ToList().IndexOf(line.Name);
                line.ProfitAndLoss.ShouldBe((decimal)(600 * (PastCrises.MovesOf("BTC")[crisis].SpotMoveInPercent + PastCrises.MovesOf("ETH")[crisis].SpotMoveInPercent)), 0.02m);
            }
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
            MarketDaysForTests.Shared.Record("ETH", FirstDay, []);
        }
    }

    [Fact]
    public async Task Too_short_a_history_measures_nothing()
    {
        const string underlyingSymbol = "VARSHORT";
        await fixture.FlattenTheDeskAsync();
        MarketDaysForTests.Shared.Record(underlyingSymbol, FirstDay, Enumerable.Repeat(-1d, ValueAtRisk.FewestDays - 1));
        await QuoteSpotAsync(underlyingSymbol);
        DeskChainGreeks[] trade = [new(underlyingSymbol, DateOnly.MaxValue, 60_000m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, 1m)])];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        try
        {
            var view = await MeasuredAsync(measured => measured.UnderlyingsWithoutHistory.Contains(underlyingSymbol));

            view.CoveredUnderlyings.ShouldNotContain(underlyingSymbol);
            view.Losses.ShouldBeNull();
            view.Crises.ShouldBeNull();
        }
        finally
        {
            await Desk.ReleaseExposureAsync(trade);
        }
    }
}
