using MarketData.Entities;

namespace MarketData.Tests;

public sealed class SimulatedOptionMarketTests
{
    private static readonly DateTimeOffset Saturday = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Expiries_are_the_next_fridays_then_the_last_friday_of_the_following_months_as_the_catalog_lists_them()
    {
        SimulatedOptionMarket.ExpiriesAfter(new DateOnly(2026, 12, 19), 4, 2).ShouldBe(
        [
            new DateOnly(2026, 12, 25),
            new DateOnly(2027, 1, 1),
            new DateOnly(2027, 1, 8),
            new DateOnly(2027, 1, 15),
            new DateOnly(2027, 1, 29),
            new DateOnly(2027, 2, 26),
        ]);
        SimulatedOptionMarket.ExpiriesAfter(new DateOnly(2026, 12, 18), 1, 0).ShouldBe([new DateOnly(2026, 12, 25)]);
        SimulatedOptionMarket.ExpiriesAfter(new DateOnly(2026, 12, 17), 2, 1).ShouldBe([new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 25), new DateOnly(2027, 1, 29)]);
        SimulatedOptionMarket.ExpiriesAfter(new DateOnly(2026, 12, 20), 0, 1).ShouldBe([new DateOnly(2027, 1, 29)]);
    }

    [Fact]
    public void Strikes_run_by_their_step_from_the_lowest_to_the_highest_share_of_the_reference_and_symbols_match_the_catalog()
    {
        SimulatedOptionMarket.StrikesAround(150m, 5m, 0.9m, 1.1m).ShouldBe([135m, 140m, 145m, 150m, 155m, 160m, 165m]);
        SimulatedOptionMarket.StrikesAround(60_000m, 1_000m, 0.5m, 1.5m).Count.ShouldBe(61);
        SimulatedOptionMarket.StrikesAround(100m, 30m, 0.5m, 1.0m).ShouldBe([60m, 90m]);
        SimulatedOptionMarket.VenueSymbolOf("BTC", new DateOnly(2026, 12, 25), 60_000m, QuotedOptionRight.Call).ShouldBe("SIM-BTC-25DEC26-60000-C");
        SimulatedOptionMarket.VenueSymbolOf("SOL", new DateOnly(2027, 1, 8), 2.5m, QuotedOptionRight.Put).ShouldBe("SIM-SOL-08JAN27-2.5-P");
    }

    [Fact]
    public void Time_to_expiry_runs_to_eight_in_the_morning_of_the_expiry_in_years_of_365_days()
    {
        SimulatedOptionMarket.YearsToExpiry(new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero), Saturday).ShouldBe(23.0 / 24 / 365, 1e-12);
        SimulatedOptionMarket.YearsToExpiry(new DateTimeOffset(2026, 12, 19, 8, 0, 0, TimeSpan.Zero), Saturday).ShouldBe(-1.0 / 24 / 365, 1e-12);
    }

    [Theory]
    [InlineData(60_000, 60_000, 0.25, 0.5, 5_968.59)]
    [InlineData(60_000, 70_000, 0.25, 0.5, 2_648.52)]
    [InlineData(60_000, 50_000, 0.25, 0.5, 11_852.94)]
    public void Calls_are_valued_with_black_without_rates(double spot, double strike, double years, double volatility, double value) =>
        SimulatedOptionMarket.BlackPrice(spot, strike, years, volatility, QuotedOptionRight.Call).ShouldBe(value, 0.05);

    [Fact]
    public void Puts_follow_the_put_call_parity_and_an_expired_or_flat_option_is_worth_its_intrinsic_value()
    {
        var call = SimulatedOptionMarket.BlackPrice(60_000, 55_000, 0.1, 0.6, QuotedOptionRight.Call);
        var put = SimulatedOptionMarket.BlackPrice(60_000, 55_000, 0.1, 0.6, QuotedOptionRight.Put);
        (call - put).ShouldBe(5_000, 1e-6);
        SimulatedOptionMarket.BlackPrice(60_000, 55_000, 0, 0.6, QuotedOptionRight.Call).ShouldBe(5_000);
        SimulatedOptionMarket.BlackPrice(60_000, 55_000, -0.1, 0.6, QuotedOptionRight.Put).ShouldBe(0);
        SimulatedOptionMarket.BlackPrice(50_000, 55_000, 0.1, 0, QuotedOptionRight.Put).ShouldBe(5_000);
        SimulatedOptionMarket.BlackPrice(60_000, 55_000, 0.1, -0.1, QuotedOptionRight.Call).ShouldBe(5_000);
    }

    [Fact]
    public void A_quote_brackets_the_value_by_two_percent_on_the_tick_with_the_mark_and_volatility_of_the_simulation()
    {
        var quote = SimulatedOptionMarket.QuoteOf("SIM-BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 60_000, 0.25, 0.5, Saturday);

        quote.VenueSymbol.ShouldBe("SIM-BTC-25DEC26-60000-C");
        (quote.Strike, quote.Right).ShouldBe((60_000m, QuotedOptionRight.Call));
        quote.MarkPrice.ShouldBe(5_968.5m);
        quote.BidPrice.ShouldBe(5_849m);
        quote.AskPrice.ShouldBe(6_088m);
        quote.MarkImpliedVolatility.ShouldBe(0.5);
        (quote.BidAmount, quote.AskAmount, quote.QuotedAt).ShouldBe((10m, 10m, Saturday));
    }

    [Fact]
    public void A_worthless_option_has_no_bid_and_a_one_tick_ask()
    {
        var quote = SimulatedOptionMarket.QuoteOf("SIM-BTC-25DEC26-90000-C", 90_000m, QuotedOptionRight.Call, 60_000, 0.001, 0.5, Saturday);

        quote.BidPrice.ShouldBeNull();
        quote.BidAmount.ShouldBeNull();
        quote.AskPrice.ShouldBe(0.5m);
        quote.MarkPrice.ShouldBe(0m);
    }

    [Fact]
    public void A_cheap_option_keeps_a_spread_of_at_least_one_tick_each_side()
    {
        var quote = SimulatedOptionMarket.QuoteOf("SIM-ETH-25DEC26-3500-C", 3_500m, QuotedOptionRight.Call, 3_000, 0.02, 0.7, Saturday);

        (quote.AskPrice - quote.BidPrice).ShouldNotBeNull().ShouldBeGreaterThanOrEqualTo(1m);
        (quote.AskPrice!.Value % 0.5m, quote.BidPrice!.Value % 0.5m).ShouldBe((0m, 0m));
    }
}
