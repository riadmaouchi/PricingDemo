namespace Pricing.Entities.Tests;

public sealed class MarketCarryTests
{
    private const double Spot = 60_000;
    private const double Years = 29.0 / 365;
    private static readonly double[] Strikes = [50_000, 55_000, 58_000, 60_000, 62_000, 65_000, 70_000, 120_000];

    private static (double[] Strikes, OptionRight[] Rights, OptionMarketQuote[] Quotes) QuotedChain(UnderlyingMarket market, double halfSpread = 10)
    {
        var strikes = Strikes.SelectMany(strike => new[] { strike, strike }).ToArray();
        var rights = Strikes.SelectMany(_ => new[] { OptionRight.Call, OptionRight.Put }).ToArray();
        var quotes = strikes.Select((strike, index) =>
        {
            var fair = BlackScholesModel.Value(market, rights[index], strike, Years).TheoreticalValue;
            return new OptionMarketQuote(fair - halfSpread, fair + halfSpread, double.NaN);
        }).ToArray();
        return (strikes, rights, quotes);
    }

    [Fact]
    public void Recovers_the_forward_and_discount_factor_the_market_prices_with()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var (strikes, rights, quotes) = QuotedChain(market);

        var carry = MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldNotBeNull();

        carry.Forward.ShouldBe(Spot * Math.Exp(0.05 * Years), 1e-6);
        carry.DiscountFactor.ShouldBe(Math.Exp(-0.06 * Years), 1e-9);
        carry.PairedStrikes.ShouldBe(7);
    }

    [Fact]
    public void An_inverse_venue_converted_in_dollars_discounts_with_spot_over_forward()
    {
        var forward = 60_700.0;
        var strikes = Strikes.SelectMany(strike => new[] { strike, strike }).ToArray();
        var rights = Strikes.SelectMany(_ => new[] { OptionRight.Call, OptionRight.Put }).ToArray();
        var inverseMarket = new UnderlyingMarket(forward, 0.5, 0, 0);
        var quotes = strikes.Select((strike, index) =>
        {
            var inUnderlying = BlackScholesModel.Value(inverseMarket, rights[index], strike, Years).TheoreticalValue / forward;
            var inDollars = inUnderlying * Spot;
            return new OptionMarketQuote(inDollars - 5, inDollars + 5, double.NaN);
        }).ToArray();

        var carry = MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldNotBeNull();

        carry.Forward.ShouldBe(forward, 1e-6);
        carry.DiscountFactor.ShouldBe(Spot / forward, 1e-9);
    }

    [Fact]
    public void Applying_the_carry_reprices_the_market_exactly()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var (strikes, rights, quotes) = QuotedChain(market);
        var carry = MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldNotBeNull();

        var implied = carry.Apply(new UnderlyingMarket(Spot, 0.5, 0.04, 0), Years);

        implied.RiskFreeRate.ShouldBe(0.06, 1e-6);
        implied.DividendYield.ShouldBe(0.01, 1e-6);
        BlackScholesModel.Value(implied, OptionRight.Call, 60_000, Years).TheoreticalValue
            .ShouldBe(BlackScholesModel.Value(market, OptionRight.Call, 60_000, Years).TheoreticalValue, 1e-4);
    }

    [Fact]
    public void An_expired_chain_keeps_its_market() =>
        new MarketCarry(61_000, 0.99, 5).Apply(new UnderlyingMarket(Spot, 0.5, 0.04, 0), 0).ShouldBe(new UnderlyingMarket(Spot, 0.5, 0.04, 0));

    [Fact]
    public void Needs_three_strikes_quoted_on_both_sides_near_the_money()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var (strikes, rights, quotes) = QuotedChain(market);
        for (var index = 0; index < quotes.Length; index++)
        {
            if (rights[index] == OptionRight.Put && strikes[index] is not (58_000 or 60_000))
            {
                quotes[index] = OptionMarketQuote.Missing;
            }
        }

        MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldBeNull();
    }

    [Fact]
    public void Ignores_one_sided_crossed_and_far_strikes()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var (strikes, rights, quotes) = QuotedChain(market);
        quotes[0] = new OptionMarketQuote(0, quotes[0].AskPrice, double.NaN);
        quotes[2] = new OptionMarketQuote(quotes[2].AskPrice + 50, quotes[2].AskPrice, double.NaN);

        var carry = MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldNotBeNull();

        carry.PairedStrikes.ShouldBe(5);
        carry.Forward.ShouldBe(Spot * Math.Exp(0.05 * Years), 1e-6);
    }

    [Fact]
    public void Gives_nothing_without_a_spot_or_with_an_implausible_parity()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var (strikes, rights, quotes) = QuotedChain(market);
        var flipped = quotes.Select((quote, index) => rights[index] == OptionRight.Call ? quotes[index + 1] : quotes[index - 1]).ToArray();

        MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, 0, Years, 0.06).ShouldBeNull();
        MarketCarry.ImpliedByPutCallParity(strikes, rights, flipped, Spot, Years, 0.06).ShouldBeNull();
    }

    [Fact]
    public void Tight_pairs_weigh_more_than_wide_ones()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var (strikes, rights, quotes) = QuotedChain(market, halfSpread: 1);
        var wide = Array.FindIndex(strikes, strike => strike == 70_000);
        quotes[wide] = new OptionMarketQuote(quotes[wide].BidPrice + 200, quotes[wide].AskPrice + 1_000, double.NaN);

        var carry = MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldNotBeNull();

        carry.Forward.ShouldBe(Spot * Math.Exp(0.05 * Years), 5);
    }

    [Fact]
    public void Three_paired_strikes_are_enough()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var (strikes, rights, quotes) = QuotedChain(market);
        for (var index = 0; index < quotes.Length; index++)
        {
            if (rights[index] == OptionRight.Put && strikes[index] is not (58_000 or 60_000 or 62_000))
            {
                quotes[index] = OptionMarketQuote.Missing;
            }
        }

        MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldNotBeNull().PairedStrikes.ShouldBe(3);
    }

    [Fact]
    public void A_locked_market_without_spread_is_not_used()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var (strikes, rights, quotes) = QuotedChain(market);
        var locked = Array.FindIndex(strikes, strike => strike == 60_000);
        quotes[locked] = new OptionMarketQuote(quotes[locked].MidPrice, quotes[locked].MidPrice, double.NaN);

        MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldNotBeNull().PairedStrikes.ShouldBe(6);
    }

    [Fact]
    public void A_strike_on_the_edge_of_the_near_the_money_window_is_used()
    {
        var market = new UnderlyingMarket(Spot, 0.5, 0.06, 0.01);
        var edgeStrike = Spot * Math.Exp(MarketCarry.NearTheMoneyWindow * 0.999999);
        double[] strikes = [58_000, 58_000, 60_000, 60_000, edgeStrike, edgeStrike];
        OptionRight[] rights = [OptionRight.Call, OptionRight.Put, OptionRight.Call, OptionRight.Put, OptionRight.Call, OptionRight.Put];
        var quotes = strikes.Select((strike, index) =>
        {
            var fair = BlackScholesModel.Value(market, rights[index], strike, Years).TheoreticalValue;
            return new OptionMarketQuote(fair - 1, fair + 1, double.NaN);
        }).ToArray();

        MarketCarry.ImpliedByPutCallParity(strikes, rights, quotes, Spot, Years, 0.06).ShouldNotBeNull().PairedStrikes.ShouldBe(3);
    }

    private static MarketCarry? CarryOfParity(double discountFactor, double forward, double years)
    {
        double[] parityStrikes = [59_000, 59_000, 60_000, 60_000, 61_000, 61_000];
        OptionRight[] rights = [OptionRight.Call, OptionRight.Put, OptionRight.Call, OptionRight.Put, OptionRight.Call, OptionRight.Put];
        OptionMarketQuote[] quotes =
        [
            .. parityStrikes.Select((strike, index) =>
            {
                var mid = rights[index] == OptionRight.Put ? 2_000 : 2_000 + (discountFactor * (forward - strike));
                return new OptionMarketQuote(mid - 8, mid + 8, double.NaN);
            }),
        ];
        return MarketCarry.ImpliedByPutCallParity(parityStrikes, rights, quotes, Spot, years, 0.06);
    }

    [Fact]
    public void On_a_one_day_expiry_a_parity_implying_a_sixty_percent_rate_keeps_the_calibrated_rate_and_only_reads_the_forward()
    {
        const double oneDay = 1.0 / 365;
        var noisyDiscountFactor = Math.Exp(-0.60 * oneDay);

        var carry = CarryOfParity(noisyDiscountFactor, 60_050, oneDay).ShouldNotBeNull();

        carry.DiscountFactor.ShouldBe(Math.Exp(-0.06 * oneDay), 1e-12);
        carry.Forward.ShouldBe(60_050, 1.0);
        (-Math.Log(carry.DiscountFactor) / oneDay).ShouldBe(0.06, 1e-9);
    }

    [Theory]
    [InlineData(0.30, true)]
    [InlineData(0.32, false)]
    [InlineData(-0.18, true)]
    [InlineData(-0.20, false)]
    public void A_regressed_discount_factor_is_kept_only_within_twenty_five_points_of_the_calibrated_rate(double impliedRate, bool kept)
    {
        var discountFactor = Math.Exp(-impliedRate * Years);

        var carry = CarryOfParity(discountFactor, 60_200, Years).ShouldNotBeNull();

        carry.DiscountFactor.ShouldBe(kept ? discountFactor : Math.Exp(-0.06 * Years), 1e-12);
    }

    [Fact]
    public void A_parity_without_a_maturity_left_implies_no_carry() =>
        CarryOfParity(1, 60_000, 0).ShouldBeNull();

    [Fact]
    public void A_forward_beyond_the_near_the_money_window_is_implausible() =>
        CarryOfParity(Math.Exp(-0.06 * Years), 90_000, Years).ShouldBeNull();
}
