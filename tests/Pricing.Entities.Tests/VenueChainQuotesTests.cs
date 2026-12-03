namespace Pricing.Entities.Tests;

public sealed class VenueChainQuotesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 22, 0, 0, TimeSpan.Zero);

    private static VenueOptionTick Tick(string symbol, double bid, DateTimeOffset quotedAt, double strike = 60_000) =>
        new(symbol, strike, OptionRight.Call, new OptionMarketQuote(bid, bid + 20, 0.5), quotedAt);

    [Fact]
    public void The_same_chain_from_the_other_feeder_changes_nothing()
    {
        var chain = new VenueChainQuotes();
        VenueOptionTick[] fromFeederA = [Tick("BTC-25DEC26-60000-C", 3_600, Now), Tick("BTC-25DEC26-65000-C", 1_200, Now.AddMilliseconds(2), 65_000)];

        chain.Merge(fromFeederA).ShouldBeTrue();
        chain.Merge([.. fromFeederA]).ShouldBeFalse();

        chain.Latest.Count.ShouldBe(2);
    }

    [Fact]
    public void Each_option_keeps_its_newest_quote_whichever_feeder_delivered_it()
    {
        var chain = new VenueChainQuotes();
        chain.Merge([Tick("BTC-25DEC26-60000-C", 3_600, Now), Tick("BTC-25DEC26-65000-C", 1_200, Now.AddMilliseconds(5), 65_000)]);

        chain.Merge([Tick("BTC-25DEC26-60000-C", 3_610, Now.AddMilliseconds(3)), Tick("BTC-25DEC26-65000-C", 1_190, Now.AddMilliseconds(1), 65_000)]).ShouldBeTrue();

        chain.Latest.Single(tick => tick.Strike == 60_000).Quote.BidPrice.ShouldBe(3_610);
        chain.Latest.Single(tick => tick.Strike == 65_000).Quote.BidPrice.ShouldBe(1_200);
        chain.LatestQuotedAt.ShouldBe(Now.AddMilliseconds(5));
    }

    [Fact]
    public void Inverse_and_linear_listings_of_the_same_strike_stay_apart()
    {
        var chain = new VenueChainQuotes();

        chain.Merge([Tick("BTC-25DEC26-60000-C", 3_600, Now), Tick("BTC_USDC-25DEC26-60000-C", 3_590, Now)]);

        chain.Latest.Count.ShouldBe(2);
    }

    [Fact]
    public void An_empty_chain_accepts_nothing() => new VenueChainQuotes().Merge([]).ShouldBeFalse();
}
