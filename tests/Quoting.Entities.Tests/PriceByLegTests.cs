namespace Quoting.Entities.Tests;

public sealed class PriceByLegTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
    private static readonly QuotedStrategy CallSpread = QuotedStrategy.Of("Call spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell)]);

    private static OptionPricingInputs Valued(double value) =>
        new(value, 5m, ScreenMarket.None, new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", Delta: 0.5));

    private static QuoteStream Streaming(QuotedStrategy strategy)
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", strategy, 3m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [Call60.OptionId] = Valued(3_000), [Call65.OptionId] = Valued(1_200) }, Now);
        return stream;
    }

    private static readonly LegQuote[] TwoWayLegs = [new LegQuote(Call60.OptionId, 2_980m, 3_020m), new LegQuote(Call65.OptionId, 1_190m, 1_215m)];

    [Fact]
    public void A_package_priced_by_leg_buys_what_the_client_sells_at_its_bid_and_sells_what_the_client_buys_at_its_ask()
    {
        var stream = Streaming(CallSpread);

        var quote = stream.PriceByLeg(TwoWayLegs, Now, "trader-1")!.Value;

        quote.Bid.ShouldBe(2_980m - (2 * 1_215m));
        quote.Ask.ShouldBe(3_020m - (2 * 1_190m));
        stream.Mode.ShouldBe(PricingMode.Manual);
        stream.ManualLegQuotes.ShouldBe(TwoWayLegs);
        stream.Decisions[^1].Detail.ShouldEndWith("by leg 2980/3020, 1190/1215");
    }

    [Theory]
    [InlineData(ClientSide.Buy, 3_020, ClientSide.Buy, 1_190, ClientSide.Sell)]
    [InlineData(ClientSide.Sell, 2_980, ClientSide.Sell, 1_215, ClientSide.Buy)]
    public void Each_leg_of_the_trade_fills_at_its_own_price_on_the_side_the_client_takes(
        ClientSide packageSide, double firstPrice, ClientSide firstSide, double secondPrice, ClientSide secondSide)
    {
        var stream = Streaming(CallSpread);
        var quote = stream.PriceByLeg(TwoWayLegs, Now)!.Value;

        stream.Accept(quote.Version, packageSide, Guid.NewGuid(), Now);

        stream.LegFills.Select(fill => (fill.Option, fill.Side, fill.Quantity, fill.Price))
            .ShouldBe([(Call60, firstSide, 3m, (decimal)firstPrice), (Call65, secondSide, 6m, (decimal)secondPrice)]);
    }

    [Fact]
    public void A_price_for_the_whole_package_or_back_to_automatic_forgets_the_leg_prices()
    {
        var stream = Streaming(CallSpread);
        stream.PriceByLeg(TwoWayLegs, Now);

        stream.PriceManually(500m, 700m, Now);
        stream.ManualLegQuotes.ShouldBeNull();

        stream.PriceByLeg(TwoWayLegs, Now);
        stream.AdjustAutomaticPricing(AutomaticPricing.Default, Now);
        stream.ManualLegQuotes.ShouldBeNull();
    }

    [Fact]
    public void Leg_prices_survive_a_restart()
    {
        var stream = Streaming(CallSpread);
        stream.PriceByLeg(TwoWayLegs, Now);

        QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2)).ManualLegQuotes.ShouldBe(TwoWayLegs);
    }

    [Fact]
    public void A_price_by_leg_names_every_leg_once_with_a_positive_two_way_price_and_never_prices_a_single_option()
    {
        var stream = Streaming(CallSpread);

        Should.Throw<ArgumentException>(() => stream.PriceByLeg([TwoWayLegs[0]], Now));
        Should.Throw<ArgumentException>(() => stream.PriceByLeg([TwoWayLegs[0], new LegQuote(Guid.NewGuid(), 1m, 2m)], Now));
        Should.Throw<ArgumentException>(() => stream.PriceByLeg([TwoWayLegs[0], new LegQuote(Call65.OptionId, 1_215m, 1_190m)], Now));
        Should.Throw<ArgumentException>(() => stream.PriceByLeg([TwoWayLegs[0], new LegQuote(Call65.OptionId, 0m, 1_190m)], Now));
        Should.Throw<ArgumentException>(() => Streaming(QuotedStrategy.OfOneOption(Call60)).PriceByLeg([TwoWayLegs[0]], Now));
        stream.ManualLegQuotes.ShouldBeNull();
    }

    [Fact]
    public void A_price_by_leg_whose_package_crosses_the_desk_fair_is_refused_like_any_manual_price()
    {
        var stream = Streaming(CallSpread);

        Should.Throw<ArgumentException>(() => stream.PriceByLeg([new LegQuote(Call60.OptionId, 3_100m, 3_200m), new LegQuote(Call65.OptionId, 1_100m, 1_150m)], Now));
        stream.ManualLegQuotes.ShouldBeNull();
    }
}
