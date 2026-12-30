
namespace Pricing.Entities.Tests;

public sealed class OptionChainTests
{
    private static readonly OptionChainKey ChristmasChain = new("BTC", new DateOnly(2026, 12, 25));
    private static readonly DateTimeOffset ValuationTime = new(2026, 11, 25, 8, 0, 0, TimeSpan.Zero);
    private static readonly UnderlyingMarket BitcoinMarket = new(Spot: 60_000, Volatility: 0.55, RiskFreeRate: 0.04, DividendYield: 0);

    [Fact]
    public void Chain_revaluation_gives_the_same_values_as_pricing_each_option_alone()
    {
        var listedOptions = new[]
        {
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 50_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Put, 50_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 70_000),
        };
        var chain = new OptionChain(ChristmasChain, listedOptions, OptionChain.DefaultExpiryCutoff);
        var valuations = new OptionValuation[chain.Count];

        chain.RevalueInto(BitcoinMarket, ValuationTime, valuations);

        var yearsToExpiry = YearFraction.Actual365Fixed(ValuationTime, chain.ExpiresAt);
        for (var index = 0; index < listedOptions.Length; index++)
        {
            valuations[index].ShouldBe(BlackScholesModel.Value(BitcoinMarket, listedOptions[index].Right, listedOptions[index].Strike, yearsToExpiry));
        }
    }

    [Theory]
    [InlineData(0.62, 0.62)]
    [InlineData(0, DeskVolatilityMarks.LowestDeskVolatility)]
    public void An_option_of_the_chain_is_valued_with_its_greeks_at_another_volatility_never_below_the_lowest_of_the_desk(double volatility, double volatilityUsed)
    {
        var chain = new OptionChain(
            ChristmasChain,
            [new ListedOption(Guid.NewGuid(), OptionRight.Call, 50_000), new ListedOption(Guid.NewGuid(), OptionRight.Put, 58_000)],
            OptionChain.DefaultExpiryCutoff);
        var yearsToExpiry = YearFraction.Actual365Fixed(ValuationTime, chain.ExpiresAt);

        var valuation = chain.ValuationAtVolatility(BitcoinMarket, yearsToExpiry, 1, volatility);

        valuation.ShouldBe(BlackScholesModel.Value(BitcoinMarket with { Volatility = volatilityUsed }, OptionRight.Put, 58_000, yearsToExpiry));
        chain.ValueAtVolatility(BitcoinMarket, yearsToExpiry, 1, volatility).ShouldBe(valuation.TheoreticalValue);
    }

    [Fact]
    public void Chain_expires_at_the_expiry_cutoff_of_its_expiry_date()
    {
        var chain = new OptionChain(ChristmasChain, [], OptionChain.DefaultExpiryCutoff);

        chain.ExpiresAt.ShouldBe(new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero));
        chain.HasExpiredAt(chain.ExpiresAt.AddTicks(-1)).ShouldBeFalse();
        chain.HasExpiredAt(chain.ExpiresAt).ShouldBeTrue();
    }

    [Fact]
    public void Revaluing_into_a_too_small_destination_is_rejected()
    {
        var chain = new OptionChain(ChristmasChain, [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000)], OptionChain.DefaultExpiryCutoff);

        Should.Throw<ArgumentException>(() => chain.RevalueInto(BitcoinMarket, ValuationTime, Span<OptionValuation>.Empty))
            .Message.ShouldStartWith("Destination must hold at least 1 valuations.");
    }

    [Fact]
    public void Chain_key_round_trips_through_its_text_form()
    {
        var text = ChristmasChain.ToString();

        text.ShouldBe("BTC|2026-12-25");
        OptionChainKey.Parse(text).ShouldBe(ChristmasChain);
    }

    [Theory]
    [InlineData("BTC")]
    [InlineData("|2026-12-25")]
    public void Malformed_chain_key_is_rejected(string text) =>
        Should.Throw<FormatException>(() => OptionChainKey.Parse(text)).Message.ShouldContain("UNDERLYING|yyyy-MM-dd");

    [Fact]
    public void Year_fraction_counts_actual_days_over_365()
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        YearFraction.Actual365Fixed(start, start.AddDays(73)).ShouldBe(0.2, 1e-15);
    }

    [Fact]
    public void Market_quotes_priced_at_the_model_volatility_imply_that_volatility_on_both_sides()
    {
        var listedOptions = new[]
        {
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Put, 55_000),
            new ListedOption(Guid.NewGuid(), OptionRight.Call, 90_000),
        };
        var chain = new OptionChain(ChristmasChain, listedOptions, OptionChain.DefaultExpiryCutoff);
        var yearsToExpiry = YearFraction.Actual365Fixed(ValuationTime, chain.ExpiresAt);
        double PremiumAt(int index, double volatility) => BlackScholesModel.Value(
            BitcoinMarket with { Volatility = volatility }, listedOptions[index].Right, listedOptions[index].Strike, yearsToExpiry).TheoreticalValue;
        var quotes = new[]
        {
            new OptionMarketQuote(PremiumAt(0, 0.50), PremiumAt(0, 0.60), 0.55),
            new OptionMarketQuote(PremiumAt(1, 0.58), PremiumAt(1, 0.62), double.NaN),
            OptionMarketQuote.Missing,
        };
        var impliedVolatilities = new OptionImpliedVolatilities[chain.Count];

        chain.ImplyVolatilitiesInto(BitcoinMarket, ValuationTime, quotes, impliedVolatilities);

        impliedVolatilities[0].Bid.ShouldBe(0.50, 1e-6);
        impliedVolatilities[0].Ask.ShouldBe(0.60, 1e-6);
        impliedVolatilities[0].Mid.ShouldBeInRange(0.50, 0.60);
        impliedVolatilities[1].Bid.ShouldBe(0.58, 1e-6);
        impliedVolatilities[1].Ask.ShouldBe(0.62, 1e-6);
        double.IsNaN(impliedVolatilities[2].Mid).ShouldBeTrue();
    }
}
