using MarketData.Contracts;
using Pricing.Adapters.MessageHandlers;
using Pricing.Contracts;

namespace Pricing.Adapters.Tests;

public sealed class OptionChainQuotesTickHandlerTests
{
    [Fact]
    public void A_venue_quote_without_one_side_leaves_that_side_unknown_for_the_engine()
    {
        var tick = new OptionChainQuotesTick("BTC", new DateOnly(2026, 12, 25), "deribit", new DateTimeOffset(2026, 11, 26, 16, 0, 0, TimeSpan.Zero),
        [
            new ListedOptionQuoteLine("BTC-25DEC26-60000-C", 60_000m, "Call", 2_400m, 2_500m, 2_450m, 0.55, 32.3m, 23.1m),
            new ListedOptionQuoteLine("BTC-25DEC26-60000-P", 60_000m, "Put", null, 1_950m, null, null, QuotedAt: new DateTimeOffset(2026, 11, 26, 15, 59, 59, TimeSpan.Zero)),
        ]);

        var marketQuotes = OptionChainQuotesTickHandler.ToMarketQuotes(tick);

        marketQuotes.Venue.ShouldBe("deribit");
        marketQuotes.Quotes[0].ShouldBe(new OptionMarketQuoteLine(60_000, OptionRightCode.Call, 2_400, 2_500, 0.55, 32.3, 23.1, new DateTimeOffset(2026, 11, 26, 16, 0, 0, TimeSpan.Zero), "BTC-25DEC26-60000-C"));
        marketQuotes.Quotes[1].Right.ShouldBe(OptionRightCode.Put);
        double.IsNaN(marketQuotes.Quotes[1].BidPrice).ShouldBeTrue();
        double.IsNaN(marketQuotes.Quotes[1].MarkImpliedVolatility).ShouldBeTrue();
        double.IsNaN(marketQuotes.Quotes[1].AskAmount).ShouldBeTrue();
        marketQuotes.Quotes[1].QuotedAt.ShouldBe(new DateTimeOffset(2026, 11, 26, 15, 59, 59, TimeSpan.Zero));
        marketQuotes.Quotes[1].VenueSymbol.ShouldBe("BTC-25DEC26-60000-P");
    }

    [Fact]
    public void The_forward_of_the_venue_reaches_the_engine_timed_like_the_chain_and_only_when_both_prices_are_known()
    {
        var quotedAt = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        var tick = new OptionChainQuotesTick("BTC", new DateOnly(2026, 12, 25), "deribit", quotedAt, [], 60_300.5m, 60_000m, IsForwardFuturesPrice: true);

        OptionChainQuotesTickHandler.ToMarketQuotes(tick).Forward.ShouldBe(new VenueForwardLine(60_300.5, 60_000, true, quotedAt));
        OptionChainQuotesTickHandler.ToMarketQuotes(tick with { ForwardIndexPrice = null }).Forward.ShouldBeNull();
        OptionChainQuotesTickHandler.ToMarketQuotes(tick with { ForwardPrice = 0m }).Forward.ShouldBeNull();
    }
}
