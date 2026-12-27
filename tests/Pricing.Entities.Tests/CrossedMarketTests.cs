namespace Pricing.Entities.Tests;

public sealed class CrossedMarketTests
{
    private const int Deribit = 0;
    private const int Bybit = 2;
    private const int Okx = 3;

    [Fact]
    public void The_best_bid_and_the_best_ask_remember_the_venue_they_come_from()
    {
        var bybit = new OptionMarketQuote(30_180, 30_250, 0.5, 2, 3, Bybit, Bybit);
        var okx = new OptionMarketQuote(30_050, 30_115, 0.51, 4, 5, Okx, Okx);

        var market = bybit.BestWith(okx);

        (market.BidPrice, market.BidAmount, market.BidVenue).ShouldBe((30_180, 2, Bybit));
        (market.AskPrice, market.AskAmount, market.AskVenue).ShouldBe((30_115, 5, Okx));
        market.IsCrossed.ShouldBeTrue();
        market.IsTwoWay.ShouldBeFalse();
        double.IsPositiveInfinity(market.Spread).ShouldBeTrue();
    }

    [Fact]
    public void Venues_quoting_the_same_price_add_their_sizes_under_the_venue_seen_first()
    {
        var deribit = new OptionMarketQuote(100, 110, 0.5, 1, 1, Deribit, Deribit);
        var okx = new OptionMarketQuote(100, 110, 0.5, 2, 3, Okx, Okx);

        var market = deribit.BestWith(okx);

        (market.BidAmount, market.BidVenue, market.AskAmount, market.AskVenue).ShouldBe((3, Deribit, 4, Deribit));
    }

    [Fact]
    public void A_one_sided_venue_leaves_the_other_side_to_the_venue_that_quotes_it()
    {
        var bidOnly = new OptionMarketQuote(100, double.NaN, double.NaN, 1, double.NaN, Okx, Okx);
        var askOnly = new OptionMarketQuote(double.NaN, 110, 0.6, double.NaN, 2, Bybit, Bybit);

        var market = bidOnly.BestWith(askOnly);

        (market.BidVenue, market.AskVenue, market.MarkImpliedVolatility).ShouldBe((Okx, Bybit, 0.6));
        market.Spread.ShouldBe(10);
        new OptionMarketQuote(100, 100, 0.5).IsCrossed.ShouldBeFalse();
        new OptionMarketQuote(100, 100, 0.5).IsTwoWay.ShouldBeFalse();
    }

    [Fact]
    public void A_side_quoted_at_zero_is_no_side_at_all()
    {
        new OptionMarketQuote(100, 0, 0.5).IsCrossed.ShouldBeFalse();
        new OptionMarketQuote(0, 100, 0.5).IsTwoWay.ShouldBeFalse();
        double.IsPositiveInfinity(new OptionMarketQuote(0, 100, 0.5).Spread).ShouldBeTrue();
        new OptionMarketQuote(90, 100, 0.5).IsTwoWay.ShouldBeTrue();
    }

    private static VenueTakerFee FeeOf(int venue) => VenueTakerFee.Of(venue == Okx ? "okx" : "bybit");

    [Fact]
    public void A_crossed_market_earns_its_gap_less_the_taker_fee_of_each_venue()
    {
        var crossed = CrossedMarket.Of(new OptionMarketQuote(30_180, 100, 0.5, 2, 5, Bybit, Okx), 60_000, FeeOf).ShouldNotBeNull();

        (crossed.BuyVenue, crossed.BuyPrice, crossed.SellVenue, crossed.SellPrice, crossed.Amount).ShouldBe((Okx, 100, Bybit, 30_180, 2));
        crossed.FeesInDollars.ShouldBe(7 + 18, 1e-9);
        crossed.NetInDollars.ShouldBe(30_080 - 25, 1e-9);
    }

    [Theory]
    [InlineData(0, 5, 5)]
    [InlineData(2, double.NaN, 2)]
    [InlineData(double.NaN, 0, double.NaN)]
    public void The_amount_of_a_crossed_market_is_the_smaller_one_shown(double bidAmount, double askAmount, double amount) =>
        CrossedMarket.Of(new OptionMarketQuote(110, 100, 0.5, bidAmount, askAmount), 60_000, FeeOf).ShouldNotBeNull().Amount.ShouldBe(amount);

    [Theory]
    [InlineData(100, 110, 60_000)]
    [InlineData(100, 100, 60_000)]
    [InlineData(110, 100, 0)]
    [InlineData(110, 100, double.NaN)]
    public void Nothing_is_crossed_on_an_ordinary_market_or_without_a_spot(double bid, double ask, double spot) =>
        CrossedMarket.Of(new OptionMarketQuote(bid, ask, 0.5), spot, FeeOf).ShouldBeNull();
}
