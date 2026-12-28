using MarketHistory.Entities;

namespace MarketHistory.Tests;

public sealed class OptionMidTests
{
    private static RecordedOptionQuote Quoted(decimal? bid, decimal? ask, string venue = "deribit", decimal strike = 90_000m, string right = "Call") =>
        new("BTC", new DateOnly(2026, 12, 25), venue, $"{venue}-{strike}-{right}", strike, right, bid, ask, 1m, null, new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void One_venue_far_from_the_others_does_not_move_the_price()
    {
        OptionMid.Of([Quoted(100m, 120m), Quoted(110m, 120m, "okx"), Quoted(900m, 1_000m, "bybit")])
            .ShouldBe([new OptionMid(90_000m, "Call", 115m, 3)]);
        OptionMid.Of([Quoted(100m, 120m), Quoted(110m, 130m, "okx")])
            .ShouldBe([new OptionMid(90_000m, "Call", 115m, 2)]);
    }

    [Fact]
    public void A_venue_without_a_two_way_market_is_set_aside_and_an_option_without_any_has_no_price()
    {
        OptionMid.Of([Quoted(100m, 100m), Quoted(null, 300m, "okx"), Quoted(300m, null, "bybit"), Quoted(0m, 300m, "binance"), Quoted(301m, 300m, "alpaca")])
            .ShouldBe([new OptionMid(90_000m, "Call", 100m, 1)]);
        OptionMid.Of([Quoted(null, 300m)]).ShouldBeEmpty();
    }

    [Fact]
    public void Options_are_told_by_strike_then_right()
    {
        OptionMid.Of([Quoted(1m, 1m, strike: 95_000m), Quoted(2m, 2m, right: "Put"), Quoted(3m, 3m)])
            .Select(mid => (mid.Strike, mid.Right, mid.Price))
            .ShouldBe([(90_000m, "Call", 3m), (90_000m, "Put", 2m), (95_000m, "Call", 1m)]);
    }
}
