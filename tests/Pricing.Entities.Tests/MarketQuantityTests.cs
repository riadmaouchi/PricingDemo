namespace Pricing.Entities.Tests;

public sealed class MarketQuantityTests
{
    [Fact]
    public void The_best_price_brings_its_own_quantity()
    {
        var deribit = new OptionMarketQuote(3_580, 3_620, 0.49, BidAmount: 32.3, AskAmount: 23.1);
        var okx = new OptionMarketQuote(3_590, 3_640, double.NaN, BidAmount: 5, AskAmount: 7);

        var best = deribit.BestWith(okx);

        best.ShouldBe(new OptionMarketQuote(3_590, 3_620, 0.49, 5, 23.1));
    }

    [Fact]
    public void Venues_quoting_the_same_price_add_their_quantities()
    {
        var best = new OptionMarketQuote(3_580, 3_620, 0.49, 10, 2).BestWith(new OptionMarketQuote(3_580, 3_620, 0.5, 4));

        best.BidAmount.ShouldBe(14);
        best.AskAmount.ShouldBe(2);
    }

    [Fact]
    public void A_side_one_venue_does_not_quote_keeps_the_other_venue_quantity()
    {
        var best = OptionMarketQuote.Missing.BestWith(new OptionMarketQuote(double.NaN, 3_620, 0.49, double.NaN, 23.1));

        double.IsNaN(best.BidAmount).ShouldBeTrue();
        best.AskAmount.ShouldBe(23.1);
    }

    [Theory]
    [InlineData(0.0, 3_620.0)]
    [InlineData(3_580.0, 0.0)]
    [InlineData(-1.0, 3_620.0)]
    public void A_market_without_two_sides_has_no_mid(double bid, double ask) =>
        double.IsNaN(new OptionMarketQuote(bid, ask, 0.5).MidPrice).ShouldBeTrue();

    [Fact]
    public void The_mid_is_halfway_between_bid_and_ask() =>
        new OptionMarketQuote(3_580, 3_620, double.NaN).MidPrice.ShouldBe(3_600);

    [Theory]
    [InlineData(0.0, 0.0, 0.0, false)]
    [InlineData(-1.0, -1.0, -1.0, false)]
    [InlineData(3_580.0, 0.0, 0.0, true)]
    [InlineData(0.0, 3_620.0, 0.0, true)]
    [InlineData(0.0, 0.0, 0.49, true)]
    public void An_option_is_quoted_when_any_side_or_the_mark_volatility_is_known(double bid, double ask, double mark, bool isQuoted) =>
        new OptionMarketQuote(bid, ask, mark).IsQuoted.ShouldBe(isQuoted);

    [Fact]
    public void The_first_venue_mark_volatility_wins_unless_it_has_none()
    {
        new OptionMarketQuote(1, 2, 0.49).BestWith(new OptionMarketQuote(1, 2, 0.6)).MarkImpliedVolatility.ShouldBe(0.49);
        new OptionMarketQuote(1, 2, 0).BestWith(new OptionMarketQuote(1, 2, 0.6)).MarkImpliedVolatility.ShouldBe(0.6);
    }

    [Fact]
    public void A_venue_quoting_zero_does_not_replace_a_real_price_nor_its_quantity()
    {
        var best = new OptionMarketQuote(3_580, 3_620, 0.49, 10, 20).BestWith(new OptionMarketQuote(0, 0, 0.5, 99, 99));

        best.ShouldBe(new OptionMarketQuote(3_580, 3_620, 0.49, 10, 20));
    }

    [Fact]
    public void A_real_price_replaces_a_zero_one_with_its_quantity()
    {
        var best = new OptionMarketQuote(0, 0, 0.49, 99, 99).BestWith(new OptionMarketQuote(3_580, 3_620, 0.5, 10, 20));

        best.ShouldBe(new OptionMarketQuote(3_580, 3_620, 0.49, 10, 20));
    }

    [Fact]
    public void At_the_same_price_a_venue_without_quantity_keeps_the_other_venue_quantity()
    {
        var best = new OptionMarketQuote(3_580, 3_620, 0.49, 0, 20).BestWith(new OptionMarketQuote(3_580, 3_620, 0.5, 10, 0));

        best.BidAmount.ShouldBe(10);
        best.AskAmount.ShouldBe(20);
    }
}
