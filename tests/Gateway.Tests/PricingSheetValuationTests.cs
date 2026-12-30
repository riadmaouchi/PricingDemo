using System.Runtime.CompilerServices;
using Gateway.OptionChainStreaming;
using Gateway.PricingSheets;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Pricing.Contracts;

namespace Gateway.Tests;

public sealed class PricingSheetValuationTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    private static readonly OptionChainTheoreticalValuesUpdate ListedChain = new(
        "BTC",
        Christmas,
        4,
        DateTimeOffset.UnixEpoch,
        60_000,
        DateTimeOffset.UnixEpoch,
        1,
        false,
        false,
        OptionTheoreticalValueColumns.Of([
            new OptionTheoreticalValueLine(Guid.NewGuid(), OptionRightCode.Call, 60_000, 3_000, 0.5, 0.0001, 70, -90, 30,
                2_990, 3_010, 0.52, 0.53, 0.54, 0.53, 5, 4, 6, 0.55, DeskFairValue: 3_120, DeskVolatility: 0.57),
        ]),
        0.55,
        60_100);

    private readonly IGrainFactory grains = Substitute.For<IGrainFactory>();
    private readonly IUnderlyingGrain underlying = Substitute.For<IUnderlyingGrain>();

    public PricingSheetValuationTests() => grains.GetGrain<IUnderlyingGrain>("BTC", Arg.Any<string?>()).Returns(underlying);

    private PricingSheetValuation ValuationOver(IOptionChainUpstream upstream, TimeProvider? clock = null) =>
        new(new OptionChainFeeds(upstream, Options.Create(new OptionChainFeedsOptions()), clock ?? TestClock.Current, NullLogger<OptionChainFeeds>.Instance), grains, clock ?? TestClock.Current);

    [Fact]
    public async Task A_listed_option_takes_its_values_from_its_chain_with_the_desk_fair_and_the_screen()
    {
        var values = await ValuationOver(new ChainsListed(ListedChain)).ValueAsync([new PricingSheetRowMessage("btc", "2026-12-25", 60_000, "Call")], TestContext.Current.CancellationToken);

        var value = values.ShouldHaveSingleItem();
        value.Source.ShouldBe(PricingSheetValueMessage.Listed);
        (value.TheoreticalValue, value.DeskFairValue, value.Delta, value.BidPrice, value.AskPrice, value.ModelVolatility, value.Forward)
            .ShouldBe((3_000, 3_120, 0.5, 2_990, 3_010, 0.55, 60_100));
        await underlying.DidNotReceiveWithAnyArgs().ValueUnlistedOptionAsync(default, default, default);
    }

    [Fact]
    public async Task A_strike_the_chain_does_not_list_is_valued_on_the_surface()
    {
        underlying.ValueUnlistedOptionAsync(Christmas, 61_000, OptionRightCode.Put)
            .Returns(new UnlistedOptionReading(Christmas, 61_000, OptionRightCode.Put, null, 4_200, -0.6, 0.0001, 72, -95, 0.56, 60_100, 0.04, "Futures", 0.02));

        var value = (await ValuationOver(new ChainsListed(ListedChain)).ValueAsync([new PricingSheetRowMessage("BTC", "2026-12-25", 61_000, "Put")], TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        value.Source.ShouldBe(PricingSheetValueMessage.Unlisted);
        (value.TheoreticalValue, value.DeskFairValue, value.Delta, value.ModelVolatility, value.Forward).ShouldBe((4_200, 4_200, -0.6, 0.56, 60_100));
        double.IsNaN(value.BidPrice).ShouldBeTrue();
    }

    [Fact]
    public async Task An_expiry_no_venue_lists_is_valued_on_the_surface_and_a_surface_refusal_is_named()
    {
        var march = new DateOnly(2027, 3, 26);
        underlying.ValueUnlistedOptionAsync(march, 70_000, OptionRightCode.Call)
            .Returns(new UnlistedOptionReading(march, 70_000, OptionRightCode.Call, "SurfaceOutsideTheSpreads"));

        var value = (await ValuationOver(new ChainsListed(ListedChain)).ValueAsync([new PricingSheetRowMessage("BTC", "2027-03-26", 70_000, "Call")], TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        value.Source.ShouldBe(PricingSheetValueMessage.Unavailable);
        value.Refusal.ShouldBe("SurfaceOutsideTheSpreads");
    }

    [Fact]
    public async Task Listed_rows_with_a_volatility_of_their_own_are_valued_at_it_in_one_call_and_keep_the_screen()
    {
        var chain = Substitute.For<IOptionChainGrain>();
        var listedCall = ListedChain.Values.OptionIds[0];
        OptionAtVolatility[] asked = [];
        grains.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For("BTC", Christmas), Arg.Any<string?>()).Returns(chain);
        chain.ValueAtVolatilitiesAsync(Arg.Do<OptionAtVolatility[]>(options => asked = options))
            .Returns([new OptionValuationReading(4_000, 0.55, 0.0002, 80, -99), null]);

        var values = await ValuationOver(new ChainsListed(ListedChain)).ValueAsync(
            [
                new PricingSheetRowMessage("BTC", "2026-12-25", 60_000, "Call"),
                new PricingSheetRowMessage("BTC", "2026-12-25", 60_000, "Call", 0.7),
                new PricingSheetRowMessage("BTC", "2026-12-25", 60_000, "Call", 0.8),
            ],
            TestContext.Current.CancellationToken);

        asked.ShouldBe([new OptionAtVolatility(listedCall, 0.7), new OptionAtVolatility(listedCall, 0.8)]);
        (values[0].DeskFairValue, values[0].DeskVolatility).ShouldBe((3_120, 0.57));
        (values[1].DeskFairValue, values[1].TheoreticalValue, values[1].Delta, values[1].Gamma, values[1].Vega, values[1].Theta)
            .ShouldBe((4_000, 3_000, 0.55, 0.0002, 80, -99));
        (values[1].BidPrice, values[1].AskPrice, values[1].ModelVolatility, values[1].DeskVolatility).ShouldBe((2_990, 3_010, 0.55, 0.7));
        (values[2].Source, values[2].Refusal).ShouldBe((PricingSheetValueMessage.Unavailable, "NoSpot"));
        await chain.ReceivedWithAnyArgs(1).ValueAtVolatilitiesAsync(default!);
    }

    [Fact]
    public async Task An_unlisted_row_with_a_volatility_of_its_own_is_valued_at_it_without_the_surface()
    {
        underlying.ValueUnlistedOptionAtVolatilityAsync(Christmas, 61_000, OptionRightCode.Call, 0.7)
            .Returns(new UnlistedOptionReading(Christmas, 61_000, OptionRightCode.Call, null, 4_200, 0.6, 0.0001, 72, -95, 0.7, 60_100, 0.04, "Futures", 0.02));

        var value = (await ValuationOver(new ChainsListed(ListedChain)).ValueAsync([new PricingSheetRowMessage("BTC", "2026-12-25", 61_000, "Call", 0.7)], TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        (value.Source, value.DeskFairValue, value.DeskVolatility).ShouldBe((PricingSheetValueMessage.Unlisted, 4_200, 0.7));
        await underlying.DidNotReceiveWithAnyArgs().ValueUnlistedOptionAsync(default, default, default);
    }

    [Theory]
    [InlineData(0.0099, false)]
    [InlineData(0.01, true)]
    [InlineData(5, true)]
    [InlineData(5.01, false)]
    [InlineData(double.NaN, false)]
    public async Task A_typed_volatility_is_between_one_and_five_hundred_percent(double volatility, bool isValued)
    {
        underlying.ValueUnlistedOptionAtVolatilityAsync(Christmas, 61_000, OptionRightCode.Call, volatility)
            .Returns(new UnlistedOptionReading(Christmas, 61_000, OptionRightCode.Call, null, 1));

        var value = (await ValuationOver(new ChainsListed(ListedChain)).ValueAsync([new PricingSheetRowMessage("BTC", "2026-12-25", 61_000, "Call", volatility)], TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        value.Refusal.ShouldBe(isValued ? null : "InvalidVolatility");
    }

    [Theory]
    [InlineData("", "2026-12-25", 60_000, "Call")]
    [InlineData("BTC", "25/12/2026", 60_000, "Call")]
    [InlineData("BTC", "2026-12-25", 0, "Call")]
    [InlineData("BTC", "2026-12-25", double.NaN, "Put")]
    [InlineData("BTC", "2026-12-25", 60_000, "Straddle")]
    public async Task A_row_with_invalid_terms_is_refused_without_reaching_the_engine(string symbol, string expiry, double strike, string right)
    {
        var value = (await ValuationOver(new ChainsListed(ListedChain)).ValueAsync([new PricingSheetRowMessage(symbol, expiry, strike, right)], TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        (value.Source, value.Refusal).ShouldBe((PricingSheetValueMessage.Unavailable, "InvalidTerms"));
        await underlying.DidNotReceiveWithAnyArgs().ValueUnlistedOptionAsync(default, default, default);
    }

    [Fact]
    public async Task Only_the_listed_right_at_the_listed_strike_is_read_from_the_chain()
    {
        underlying.ValueUnlistedOptionAsync(Arg.Any<DateOnly>(), Arg.Any<double>(), Arg.Any<OptionRightCode>())
            .Returns(new UnlistedOptionReading(Christmas, 0, OptionRightCode.Put, null, 1, 2, 3, 4, 5, 6, 7, 8, "Futures", 9));
        var valuation = ValuationOver(new ChainsListed(ListedChain));

        var values = await valuation.ValueAsync(
            [
                new PricingSheetRowMessage("BTC", "2026-12-25", 60_000, "Put"),
                new PricingSheetRowMessage("BTC", "2026-12-25", 60_000.5, "Call"),
                new PricingSheetRowMessage("BTC", "2026-12-25", 60_000 + 1e-7, "Call"),
            ],
            TestContext.Current.CancellationToken);

        values.Select(value => value.Source).ShouldBe([PricingSheetValueMessage.Unlisted, PricingSheetValueMessage.Unlisted, PricingSheetValueMessage.Listed]);
        (values[0].TheoreticalValue, values[0].Delta, values[0].Gamma, values[0].Vega, values[0].Theta, values[0].ModelVolatility, values[0].Forward)
            .ShouldBe((1, 2, 3, 4, 5, 6, 7));
    }

    [Fact]
    public async Task A_sheet_of_the_most_rows_over_the_most_chains_waits_for_silent_chains_once_and_not_one_after_the_other()
    {
        underlying.ValueUnlistedOptionAsync(Arg.Any<DateOnly>(), Arg.Any<double>(), Arg.Any<OptionRightCode>())
            .Returns(new UnlistedOptionReading(Christmas, 0, OptionRightCode.Call, "NoSurface"));
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var rows = Enumerable.Range(0, PricingSheetValuation.MostRowsPerCall)
            .Select(row => new PricingSheetRowMessage("BTC", Christmas.AddDays(1 + (row % PricingSheetValuation.MostChainsPerCall)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), 60_000, "Call"))
            .ToArray();

        var valued = ValuationOver(new ChainsListed(ListedChain), clock).ValueAsync(rows, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(3));

        (await valued.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Length.ShouldBe(PricingSheetValuation.MostRowsPerCall);
    }

    [Fact]
    public async Task A_sheet_is_bounded_in_rows_and_in_chains()
    {
        var valuation = ValuationOver(new ChainsListed(ListedChain));
        var tooManyRows = Enumerable.Repeat(new PricingSheetRowMessage("BTC", "2026-12-25", 60_000, "Call"), PricingSheetValuation.MostRowsPerCall + 1).ToArray();
        var tooManyChains = Enumerable.Range(0, PricingSheetValuation.MostChainsPerCall + 1)
            .Select(day => new PricingSheetRowMessage("BTC", Christmas.AddDays(day).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), 60_000, "Call"))
            .ToArray();

        (await Should.ThrowAsync<HubException>(() => valuation.ValueAsync(tooManyRows, TestContext.Current.CancellationToken))).Message.ShouldContain("500");
        (await Should.ThrowAsync<HubException>(() => valuation.ValueAsync(tooManyChains, TestContext.Current.CancellationToken))).Message.ShouldContain("20");
    }

    private sealed class ChainsListed(OptionChainTheoreticalValuesUpdate listed) : IOptionChainUpstream
    {
        public async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(string optionChainKey, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (optionChainKey != OptionChainGrainKey.For(listed.UnderlyingSymbol, listed.ExpiryDate))
            {
                yield break;
            }

            yield return listed;
            await Task.Delay(Timeout.InfiniteTimeSpan, TestClock.Current, cancellationToken);
        }
    }
}
