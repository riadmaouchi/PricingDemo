namespace Pricing.Entities.Tests;

public sealed class ChainSmileTests
{
    private static readonly OptionChainKey ChristmasChain = new("BTC", new DateOnly(2026, 12, 25));
    private static readonly DateTimeOffset ValuationTime = new(2026, 11, 25, 8, 0, 0, TimeSpan.Zero);
    private static readonly UnderlyingMarket BitcoinMarket = new(Spot: 60_000, Volatility: 0.55, RiskFreeRate: 0.04, DividendYield: 0.01);

    private static readonly ListedOption[] Listed =
    [
        new(Guid.NewGuid(), OptionRight.Put, 50_000),
        new(Guid.NewGuid(), OptionRight.Call, 50_000),
        new(Guid.NewGuid(), OptionRight.Put, 70_000),
        new(Guid.NewGuid(), OptionRight.Call, 70_000),
    ];

    private static OptionChain Chain(params ListedOption[] listed) => new(ChristmasChain, listed.Length == 0 ? Listed : listed, OptionChain.DefaultExpiryCutoff);

    private static double Years(OptionChain chain) => YearFraction.Actual365Fixed(ValuationTime, chain.ExpiresAt);

    [Fact]
    public void Each_strike_is_valued_at_its_smile_volatility_which_is_recorded()
    {
        var chain = Chain();
        var smile = new VolatilitySmile(0.004, 0.1, -0.3, 0, 0.1, chain.ForwardOf(BitcoinMarket, ValuationTime), Years(chain), 0);
        var valuations = new OptionValuation[chain.Count];
        var volatilities = new double[chain.Count];

        chain.RevalueInto(BitcoinMarket, ValuationTime, smile, valuations, volatilities);

        for (var index = 0; index < Listed.Length; index++)
        {
            var volatility = smile.VolatilityAt(Listed[index].Strike);
            volatilities[index].ShouldBe(volatility);
            valuations[index].ShouldBe(BlackScholesModel.Value(BitcoinMarket with { Volatility = volatility }, Listed[index].Right, Listed[index].Strike, Years(chain)));
        }
    }

    [Fact]
    public void Without_a_smile_every_strike_keeps_the_calibrated_volatility()
    {
        var chain = Chain();
        var valuations = new OptionValuation[chain.Count];
        var volatilities = new double[chain.Count];

        chain.RevalueInto(BitcoinMarket, ValuationTime, smile: null, valuations, volatilities);

        volatilities.ShouldAllBe(volatility => volatility == 0.55);
        valuations[1].ShouldBe(BlackScholesModel.Value(BitcoinMarket, OptionRight.Call, 50_000, Years(chain)));
    }

    [Fact]
    public void A_strike_the_smile_cannot_value_falls_back_on_the_calibrated_volatility()
    {
        var chain = Chain();
        var brokenSmile = new VolatilitySmile(-1, 0, 0, 0, 0.1, 60_000, Years(chain), 0);
        var valuations = new OptionValuation[chain.Count];
        var volatilities = new double[chain.Count];

        chain.RevalueInto(BitcoinMarket, ValuationTime, brokenSmile, valuations, volatilities);

        volatilities.ShouldAllBe(volatility => volatility == 0.55);
    }

    [Fact]
    public void Volatilities_are_not_recorded_into_a_destination_too_short()
    {
        var chain = Chain();
        var smile = new VolatilitySmile(0.004, 0.1, -0.3, 0, 0.1, 60_000, Years(chain), 0);
        var valuations = new OptionValuation[chain.Count];
        var tooShort = new double[chain.Count - 1];

        chain.RevalueInto(BitcoinMarket, ValuationTime, smile, valuations, tooShort);

        tooShort.ShouldAllBe(volatility => volatility == 0);
        valuations[3].ShouldBe(BlackScholesModel.Value(BitcoinMarket with { Volatility = smile.VolatilityAt(70_000) }, OptionRight.Call, 70_000, Years(chain)));
    }

    [Fact]
    public void The_forward_carries_the_spot_at_the_rate_minus_the_dividend_yield()
    {
        var chain = Chain();

        chain.ForwardOf(BitcoinMarket, ValuationTime).ShouldBe(60_000 * Math.Exp((0.04 - 0.01) * Years(chain)), 1e-9);
        chain.YearsToExpiryAt(ValuationTime).ShouldBe(Years(chain));
        chain.YearsToExpiryAt(chain.ExpiresAt.AddDays(1)).ShouldBe(0);
    }

    [Fact]
    public void The_smile_is_observed_on_out_of_the_money_options_weighted_by_their_spread_in_volatility()
    {
        var chain = Chain(
            new ListedOption(Guid.NewGuid(), OptionRight.Put, 50_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 50_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 70_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Put, 70_000));
        OptionMarketQuote[] quotes = [.. Enumerable.Repeat(new OptionMarketQuote(100, 110, double.NaN), chain.Count)];
        OptionImpliedVolatilities[] implied =
        [
            new(0.60, 0.62, 0.64),
            new(0.50, 0.52, 0.54),
            new(0.48, 0.50, 0.52),
            new(0.49, 0.495, 0.50),
            new(0.51, 0.53, 0.55),
            new(0.40, 0.42, 0.44),
        ];
        var observations = new SmileObservation[chain.Count];

        var count = chain.SmileObservationsInto(forward: 60_000, quotes, implied, observations);

        count.ShouldBe(3);
        observations[..3].Select(observation => (observation.Strike, observation.Volatility)).ShouldBe([(50_000, 0.62), (60_000, 0.495), (70_000, 0.53)]);
        observations[0].Weight.ShouldBe(1 / 0.04, 1e-9);
        observations[1].Weight.ShouldBe(1 / 0.01, 1e-9);
        observations[2].Weight.ShouldBe(1 / 0.04, 1e-9);
    }

    [Fact]
    public void A_put_struck_at_the_forward_is_not_observed_but_the_call_is()
    {
        var chain = Chain(new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000), new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000));
        OptionMarketQuote[] quotes = [new(100, 110, double.NaN), new(100, 110, double.NaN)];
        OptionImpliedVolatilities[] implied = [new(0.4, 0.45, 0.5), new(0.5, 0.55, 0.6)];
        var observations = new SmileObservation[2];

        chain.SmileObservationsInto(60_000, quotes, implied, observations).ShouldBe(1);
        observations[0].Volatility.ShouldBe(0.55);
    }

    [Fact]
    public void Options_without_a_two_sided_market_or_a_mid_volatility_are_not_observed()
    {
        var chain = Chain(
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 61_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 62_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 63_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 64_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 65_000));
        OptionMarketQuote[] quotes =
        [
            new(0, 110, double.NaN),
            new(100, 110, double.NaN),
            new(100, 110, double.NaN),
            new(100, 110, double.NaN),
            new(100, 110, double.NaN),
        ];
        OptionImpliedVolatilities[] implied =
        [
            new(0.5, 0.55, 0.6),
            new(0.5, double.NaN, 0.6),
            new(double.NaN, 0.55, 0.6),
            new(0.5, 0.55, double.NaN),
            new(0.55, 0.55, 0.552),
        ];
        var observations = new SmileObservation[chain.Count];

        chain.SmileObservationsInto(60_000, quotes, implied, observations).ShouldBe(1);
        observations[0].Strike.ShouldBe(65_000);
        observations[0].Weight.ShouldBe(1 / 0.005, 1e-9);
    }

    [Fact]
    public void Tick_sizes_follow_the_market_mid_or_the_theoretical_value_when_unquoted()
    {
        var ticks = new PremiumTickSchedule(1, [new PremiumTickStep(1_000, 5)], IsQuotedInUnderlying: false);
        var chain = Chain(
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, ticks),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 61_000, ticks),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 62_000));
        OptionValuation[] valuations = [new(2_000, 0, 0, 0, 0, 0), new(2_000, 0, 0, 0, 0, 0), new(2_000, 0, 0, 0, 0, 0)];
        OptionMarketQuote[] quotes = [new(500, 600, double.NaN), OptionMarketQuote.Missing, new(500, 600, double.NaN)];
        var tickSizes = new double[3];

        chain.TickSizesInto(60_000, valuations, quotes, tickSizes);

        tickSizes[0].ShouldBe(1);
        tickSizes[1].ShouldBe(5);
        double.IsNaN(tickSizes[2]).ShouldBeTrue();
    }

    [Fact]
    public void Implying_volatilities_needs_room_for_every_option()
    {
        var chain = Chain();
        var quotes = new OptionMarketQuote[chain.Count];
        var tooShort = new OptionImpliedVolatilities[chain.Count - 1];

        Should.Throw<ArgumentException>(() => chain.ImplyVolatilitiesInto(BitcoinMarket, ValuationTime, quotes, tooShort))
            .Message.ShouldContain("4 options");
        Should.Throw<ArgumentException>(() => chain.ImplyVolatilitiesInto(BitcoinMarket, ValuationTime, quotes.AsSpan(1), new OptionImpliedVolatilities[chain.Count]));
    }

    [Fact]
    public void An_unquoted_option_has_unknown_implied_volatilities_while_the_next_one_is_still_solved()
    {
        var chain = Chain(new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000), new ListedOption(Guid.NewGuid(), OptionRight.Call, 61_000));
        var premium = BlackScholesModel.Value(BitcoinMarket, OptionRight.Call, 61_000, Years(chain)).TheoreticalValue;
        OptionMarketQuote[] quotes = [OptionMarketQuote.Missing, new(premium, premium, double.NaN)];
        var implied = new OptionImpliedVolatilities[2];

        chain.ImplyVolatilitiesInto(BitcoinMarket, ValuationTime, quotes, implied);

        implied[0].ShouldBe(OptionImpliedVolatilities.Unknown);
        implied[1].Mid.ShouldBe(0.55, 1e-6);
    }
}
