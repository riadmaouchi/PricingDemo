namespace Pricing.Entities.Tests;

public sealed class DeskVolatilityMarksTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);
    private static readonly OptionChain Chain = new(
        new OptionChainKey("BTC", new DateOnly(2027, 3, 26)),
        [new ListedOption(Guid.NewGuid(), OptionRight.Call, 50_000), new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000), new ListedOption(Guid.NewGuid(), OptionRight.Call, 72_000)],
        OptionChain.DefaultExpiryCutoff);

    [Fact]
    public void The_desk_volatility_is_the_market_one_shifted_at_the_money_and_tilted_per_ten_percent_of_moneyness()
    {
        var marks = new DeskVolatilityMarks(AtTheMoneyShift: 2, SkewShift: -1);

        marks.VolatilityOf(0.5, 0).ShouldBe(0.52, 1e-12);
        marks.VolatilityOf(0.5, 0.2).ShouldBe(0.50, 1e-12);
        marks.VolatilityOf(0.5, -0.1).ShouldBe(0.53, 1e-12);
        new DeskVolatilityMarks(-30, 0).VolatilityOf(0.1, 0).ShouldBe(DeskVolatilityMarks.LowestDeskVolatility);
    }

    [Fact]
    public void Marks_stay_within_thirty_points_at_the_money_and_twenty_of_skew()
    {
        new DeskVolatilityMarks(30, -20).IsValid.ShouldBeTrue();
        new DeskVolatilityMarks(30.1, 0).IsValid.ShouldBeFalse();
        new DeskVolatilityMarks(0, -20.1).IsValid.ShouldBeFalse();
        new DeskVolatilityMarks(double.NaN, 0).IsValid.ShouldBeFalse();
        new DeskVolatilityMarks(0, double.PositiveInfinity).IsValid.ShouldBeFalse();
        DeskVolatilityMarks.Neutral.IsNeutral.ShouldBeTrue();
        new DeskVolatilityMarks(0, 0.5).IsNeutral.ShouldBeFalse();
        new DeskVolatilityMarks(0.5, 0).IsNeutral.ShouldBeFalse();
    }

    [Fact]
    public void Neutral_marks_make_the_desk_fair_the_market_theoretical_value()
    {
        var market = new UnderlyingMarket(60_000, 0.5, 0.04, 0);
        var valuations = new OptionValuation[3];
        var volatilities = new double[3];
        Chain.RevalueInto(market, Now, null, valuations, volatilities);
        var fair = new double[3];
        var deskVolatilities = new double[3];

        Chain.DeskFairValuesInto(market, Now, DeskVolatilityMarks.Neutral, valuations, volatilities, fair, deskVolatilities);

        fair.ShouldBe(valuations.Select(valuation => valuation.TheoreticalValue));
        deskVolatilities.ShouldBe(volatilities);
    }

    [Fact]
    public void Shifted_marks_value_every_option_at_its_own_desk_volatility()
    {
        var market = new UnderlyingMarket(60_000, 0.5, 0.04, 0);
        var valuations = new OptionValuation[3];
        var volatilities = new double[3];
        Chain.RevalueInto(market, Now, null, valuations, volatilities);
        var fair = new double[3];
        var deskVolatilities = new double[3];
        var marks = new DeskVolatilityMarks(1, -2);
        var years = Chain.YearsToExpiryAt(Now);
        var forward = Chain.ForwardOf(market, Now);

        Chain.DeskFairValuesInto(market, Now, marks, valuations, volatilities, fair, deskVolatilities);

        for (var index = 0; index < 3; index++)
        {
            var expected = marks.VolatilityOf(0.5, Math.Log(Chain.Strikes[index] / forward));
            deskVolatilities[index].ShouldBe(expected, 1e-12);
            fair[index].ShouldBe(BlackScholesModel.Value(market with { Volatility = expected }, Chain.Rights[index], Chain.Strikes[index], years).TheoreticalValue, 1e-6);
        }

        fair[0].ShouldBeGreaterThan(valuations[0].TheoreticalValue);
        fair[2].ShouldBeLessThan(valuations[2].TheoreticalValue);
    }
}
