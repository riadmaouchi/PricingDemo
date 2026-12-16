namespace Quoting.Entities.Tests;

public sealed class QuotedStrategyTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
    private static readonly QuotedOption Put55 = new(Guid.NewGuid(), "BTC", Christmas, 55_000m, QuotedRight.Put);

    private static QuotedStrategy CallSpread() =>
        QuotedStrategy.Of("Call spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)]);

    private static Dictionary<Guid, OptionPricingInputs> Values(params (QuotedOption Option, double Theoretical, decimal Tick, decimal BidAmount, decimal AskAmount)[] legs) =>
        legs.ToDictionary(leg => leg.Option.OptionId, leg => new OptionPricingInputs(leg.Theoretical, leg.Tick, new ScreenMarket(null, leg.BidAmount, null, leg.AskAmount)));

    [Fact]
    public void A_call_spread_is_worth_the_bought_call_minus_the_sold_call_on_the_finest_tick()
    {
        var inputs = CallSpread().PackageInputs(Values((Call60, 3_600, 5m, 10m, 10m), (Call65, 1_500, 10m, 10m, 10m)));

        inputs.TheoreticalValue.ShouldBe(2_100);
        inputs.TickSize.ShouldBe(5m);
    }

    [Fact]
    public void The_screen_covers_as_many_packages_as_its_thinnest_leg_allows_on_the_side_the_desk_hedges()
    {
        var spread = QuotedStrategy.Of("Ratio spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell)]);

        var screen = spread.PackageInputs(Values((Call60, 3_600, 5m, 4m, 30m), (Call65, 1_500, 5m, 8m, 6m))).Screen;

        screen.AskAmount.ShouldBe(4m);
        screen.BidAmount.ShouldBe(3m);
    }

    [Fact]
    public void A_package_with_a_leg_not_valued_yet_cannot_be_quoted()
    {
        var inputs = CallSpread().PackageInputs(Values((Call60, 3_600, 5m, 10m, 10m)));

        double.IsNaN(inputs.TheoreticalValue).ShouldBeTrue();
    }

    [Fact]
    public void A_package_the_client_is_paid_to_take_is_quoted_below_zero()
    {
        var riskReversal = QuotedStrategy.Of("Risk reversal", [new StrategyLeg(Put55, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", riskReversal, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        var quote = stream.Reprice(Values((Put55, 900, 5m, 10m, 10m), (Call65, 1_500, 5m, 10m, 10m)), Now)!.Value;

        (quote.Bid, quote.Ask).ShouldBe((-610m, -590m));
    }

    [Fact]
    public void A_package_is_quoted_with_the_half_spread_of_the_trader_for_each_contract_of_its_legs()
    {
        var ratioSpread = QuotedStrategy.Of("Ratio spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 3, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", ratioSpread, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.AdjustAutomaticPricing(new AutomaticPricing(2, 0), Now);

        var quote = stream.Reprice(Values((Call60, 3_600, 5m, 10m, 10m), (Call65, 1_000, 5m, 10m, 10m)), Now)!.Value;

        (quote.Bid, quote.Ask).ShouldBe((600m - (8 * 5m), 600m + (8 * 5m)));
    }

    [Fact]
    public void Buying_a_call_spread_fills_each_leg_so_that_their_prices_add_up_to_the_package_price()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", CallSpread(), 3m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var legValues = Values((Call60, 3_601.3, 5m, 10m, 10m), (Call65, 1_500.2, 10m, 10m, 10m));
        var quote = stream.Reprice(legValues, Now)!.Value;
        var tradeId = Guid.NewGuid();

        var trade = stream.Accept(quote.Version, ClientSide.Buy, tradeId, Now).Trade!;

        trade.Price.ShouldBe(quote.Ask!.Value);
        stream.LegFills.Count.ShouldBe(2);
        var (bought, sold) = (stream.LegFills[0], stream.LegFills[1]);
        (bought.Option, bought.Side, bought.Quantity).ShouldBe((Call60, ClientSide.Buy, 3m));
        (sold.Option, sold.Side, sold.Quantity).ShouldBe((Call65, ClientSide.Sell, 3m));
        sold.Price.ShouldBe(1_500.2m);
        (bought.Price - sold.Price).ShouldBe(trade.Price);
        bought.LegTradeId.ShouldBe(QuotedStrategy.LegTradeIdOf(tradeId, 0));
        sold.LegTradeId.ShouldNotBe(bought.LegTradeId);
    }

    [Fact]
    public void Selling_a_ratio_spread_reverses_every_leg_and_scales_quantities_by_the_ratios()
    {
        var spread = QuotedStrategy.Of("Ratio spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", spread, 2m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var quote = stream.Reprice(Values((Call60, 3_600, 5m, 10m, 10m), (Call65, 1_500, 5m, 10m, 10m)), Now)!.Value;

        var trade = stream.Accept(quote.Version, ClientSide.Sell, Guid.NewGuid(), Now).Trade!;

        stream.LegFills.Select(fill => (fill.Side, fill.Quantity)).ShouldBe([(ClientSide.Sell, 2m), (ClientSide.Buy, 4m)]);
        (stream.LegFills[0].Price - (2 * stream.LegFills[1].Price)).ShouldBe(trade.Price);
    }

    [Fact]
    public void The_spread_earned_on_a_package_is_carried_by_its_most_valuable_leg_so_no_leg_is_filled_below_zero()
    {
        var strangle = QuotedStrategy.Of("Strangle", [new StrategyLeg(Put55, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Buy)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", strangle, 50m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var quote = stream.Reprice(Values((Put55, 2, 5m, 1m, 1m), (Call65, 1_500, 5m, 1m, 1m)), Now)!.Value;

        var trade = stream.Accept(quote.Version, ClientSide.Sell, Guid.NewGuid(), Now).Trade!;

        stream.LegFills[0].Price.ShouldBe(2m);
        stream.LegFills.ShouldAllBe(fill => fill.Price >= 0);
        stream.LegFills.Sum(fill => fill.Price).ShouldBe(trade.Price);
    }

    [Fact]
    public void A_bought_strangle_worth_almost_nothing_is_not_bid_below_zero()
    {
        var strangle = QuotedStrategy.Of("Strangle", [new StrategyLeg(Put55, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Buy)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", strangle, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        var quote = stream.Reprice(Values((Put55, 1, 5m, 10m, 10m), (Call65, 1, 5m, 10m, 10m)), Now)!.Value;

        quote.Bid.ShouldBeNull();
        quote.Ask.ShouldNotBeNull().ShouldBeGreaterThan(0m);
        stream.Accept(quote.Version, ClientSide.Sell, Guid.NewGuid(), Now).Rejection.ShouldBe(AcceptanceRejection.NoPriceOnThatSide);
    }

    [Fact]
    public void A_manual_price_below_zero_for_a_package_whose_legs_are_all_bought_is_refused()
    {
        var strangle = QuotedStrategy.Of("Strangle", [new StrategyLeg(Put55, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Buy)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", strangle, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(Values((Put55, 100, 5m, 10m, 10m), (Call65, 100, 5m, 10m, 10m)), Now);

        Should.Throw<ArgumentException>(() => stream.PriceManually(-10m, 250m, Now)).Message.ShouldStartWith("A package whose legs all go one way");
        Should.Throw<ArgumentException>(() => stream.PriceManually(150m, -5m, Now));
        stream.PriceManually(0m, 250m, Now).ShouldNotBeNull();
    }

    [Fact]
    public void A_single_option_is_filled_as_one_leg_carrying_the_trade_itself()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var quote = stream.Reprice(new OptionPricingInputs(3_601.3, 5m, ScreenMarket.None), Now)!.Value;
        var tradeId = Guid.NewGuid();

        var trade = stream.Accept(quote.Version, ClientSide.Buy, tradeId, Now).Trade!;

        stream.LegFills.ShouldHaveSingleItem().ShouldBe(new LegFill(tradeId, Call60, ClientSide.Buy, 1m, trade.Price));
        stream.Strategy.IsSingleOption.ShouldBeTrue();
        stream.Strategy.Name.ShouldBe("Option");
    }

    [Fact]
    public void A_leg_trade_id_is_the_same_each_time_it_is_derived()
    {
        var tradeId = Guid.NewGuid();

        QuotedStrategy.LegTradeIdOf(tradeId, 1).ShouldBe(QuotedStrategy.LegTradeIdOf(tradeId, 1));
        QuotedStrategy.LegTradeIdOf(tradeId, 1).ShouldNotBe(QuotedStrategy.LegTradeIdOf(tradeId, 2));
    }

    [Fact]
    public void The_request_of_a_strategy_records_its_legs()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", CallSpread(), 2m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        stream.Decisions[0].Detail.ShouldBe("Call spread BTC 2026-12-25 +1 60000 Call -1 65000 Call x 2");
    }

    [Fact]
    public void A_strategy_is_two_to_four_distinct_options_of_one_expiry_with_bounded_ratios()
    {
        var otherExpiry = Call65 with { OptionId = Guid.NewGuid(), ExpiryDate = Christmas.AddDays(7) };
        StrategyLeg[] fourLegs =
        [
            new StrategyLeg(Put55, 1, ClientSide.Buy),
            new StrategyLeg(Put55 with { OptionId = Guid.NewGuid(), Strike = 58_000m }, 1, ClientSide.Sell),
            new StrategyLeg(Call60, 1, ClientSide.Sell),
            new StrategyLeg(Call65, QuotedStrategy.MaximumRatio, ClientSide.Buy),
        ];

        Should.Throw<ArgumentException>(() => QuotedStrategy.Of(" ", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)]))
            .Message.ShouldStartWith("A strategy has a name.");
        Should.Throw<ArgumentException>(() => QuotedStrategy.Of("Lonely", [new StrategyLeg(Call60, 1, ClientSide.Buy)]))
            .Message.ShouldStartWith("A strategy has between 2 and 4 legs.");
        Should.Throw<ArgumentException>(() => QuotedStrategy.Of("Too many", [.. fourLegs, new StrategyLeg(Call60 with { OptionId = Guid.NewGuid() }, 1, ClientSide.Buy)]))
            .Message.ShouldStartWith("A strategy has between 2 and 4 legs.");
        Should.Throw<ArgumentException>(() => QuotedStrategy.Of("Too large", [new StrategyLeg(Call60, QuotedStrategy.MaximumRatio + 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)]))
            .Message.ShouldStartWith("Each leg has a ratio between 1 and 10.");
        Should.Throw<ArgumentException>(() => QuotedStrategy.Of("Nothing", [new StrategyLeg(Call60, 0, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)]))
            .Message.ShouldStartWith("Each leg has a ratio between 1 and 10.");
        Should.Throw<ArgumentException>(() => QuotedStrategy.Of("Cross", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65 with { OptionId = Guid.NewGuid(), UnderlyingSymbol = "ETH" }, 1, ClientSide.Sell)]))
            .Message.ShouldStartWith("Every leg of a strategy is on the same underlying.");
        QuotedStrategy.Of("Calendar", [new StrategyLeg(Call60, 1, ClientSide.Sell), new StrategyLeg(otherExpiry, 1, ClientSide.Buy)]).SpansSeveralExpiries.ShouldBeTrue();
        Should.Throw<ArgumentException>(() => QuotedStrategy.Of("Twice", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call60, 1, ClientSide.Sell)]))
            .Message.ShouldStartWith("A strategy does not repeat an option.");
        QuotedStrategy.Of("Condor", fourLegs).Legs.Count.ShouldBe(4);
        QuotedStrategy.Of(" Butterfly ", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell), new StrategyLeg(Call65 with { OptionId = Guid.NewGuid(), Strike = 70_000m }, 1, ClientSide.Buy)])
            .Name.ShouldBe("Butterfly");
    }

    [Fact]
    public void A_ratio_spread_weighs_each_leg_by_its_ratio_and_its_direction()
    {
        var spread = QuotedStrategy.Of("Ratio spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 3, ClientSide.Sell)]);

        spread.PackageInputs(Values((Call60, 3_600, 5m, 10m, 10m), (Call65, 1_000, 5m, 10m, 10m))).TheoreticalValue.ShouldBe(600);
    }

    [Fact]
    public void A_sold_leg_bought_several_times_absorbs_the_spread_divided_by_its_ratio()
    {
        var spread = QuotedStrategy.Of("Ratio spread", [new StrategyLeg(Call65, 1, ClientSide.Buy), new StrategyLeg(Call60, 2, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", spread, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var quote = stream.Reprice(Values((Call65, 1_500.2, 5m, 10m, 10m), (Call60, 3_601.3, 5m, 10m, 10m)), Now)!.Value;

        var trade = stream.Accept(quote.Version, ClientSide.Sell, Guid.NewGuid(), Now).Trade!;

        stream.LegFills[0].Price.ShouldBe(1_500.2m);
        (stream.LegFills[0].Price - (2 * stream.LegFills[1].Price)).ShouldBe(trade.Price);
        stream.LegFills[1].Price.ShouldBeGreaterThan(3_601.3m);
    }

    [Fact]
    public void A_package_is_priced_only_on_a_finite_value_and_a_positive_tick()
    {
        QuoteStream.AutomaticPrices(new OptionPricingInputs(double.NaN, 5m, ScreenMarket.None), AutomaticPricing.Default, 1m, isPackage: true).ShouldBe(AutomaticQuote.Nothing);
        QuoteStream.AutomaticPrices(new OptionPricingInputs(-600, 0m, ScreenMarket.None), AutomaticPricing.Default, 1m, isPackage: true).ShouldBe(AutomaticQuote.Nothing);
        QuoteStream.AutomaticPrices(new OptionPricingInputs(-600, 5m, ScreenMarket.None), AutomaticPricing.Default, 1m, isPackage: true).Ask.ShouldBe(-595m);
    }

    [Fact]
    public void A_single_option_without_a_tick_is_not_quoted_even_with_a_value()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        stream.Reprice(new OptionPricingInputs(3_600, 0m, ScreenMarket.None), Now).ShouldBeNull();
    }

    [Fact]
    public void The_trader_may_quote_a_package_below_zero_by_hand_but_never_a_single_option()
    {
        var riskReversal = QuotedStrategy.Of("Risk reversal", [new StrategyLeg(Put55, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)]);
        var package = new QuoteStream(Guid.NewGuid(), "client-1", riskReversal, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var single = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        package.Reprice(new Dictionary<Guid, OptionPricingInputs> { [Put55.OptionId] = new(100, 5m, ScreenMarket.None), [Call65.OptionId] = new(700, 5m, ScreenMarket.None) }, Now);
        package.PriceManually(-620m, -580m, Now)!.Value.Bid.ShouldBe(-620m);
        Should.Throw<ArgumentException>(() => package.PriceManually(-590m, -610m, Now)).Message.ShouldBe("A manual quote of a strategy has its bid below its ask.");
        Should.Throw<ArgumentException>(() => single.PriceManually(-5m, 10m, Now));
    }

    [Fact]
    public void A_calendar_spread_follows_both_chains_and_records_the_expiry_of_each_leg()
    {
        var nextMonthCall = Call60 with { OptionId = Guid.NewGuid(), ExpiryDate = new DateOnly(2027, 1, 29) };
        var calendar = QuotedStrategy.Of("Calendar", [new StrategyLeg(Call60, 1, ClientSide.Sell), new StrategyLeg(nextMonthCall, 1, ClientSide.Buy)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", calendar, 4m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

        calendar.ChainsOfItsLegs().ShouldBe([("BTC", Christmas), ("BTC", new DateOnly(2027, 1, 29))]);
        CallSpread().ChainsOfItsLegs().ShouldHaveSingleItem().ShouldBe(("BTC", Christmas));
        CallSpread().SpansSeveralExpiries.ShouldBeFalse();
        stream.Decisions[0].Detail.ShouldBe("Calendar BTC -1 2026-12-25 60000 Call +1 2027-01-29 60000 Call x 4");
        calendar.PackageInputs(Values((Call60, 3_600, 5m, 10m, 10m), (nextMonthCall, 5_100, 5m, 10m, 10m))).TheoreticalValue.ShouldBe(1_500);
    }
}
