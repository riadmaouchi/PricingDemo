using MarketData.Entities;

namespace MarketData.Tests;

public sealed class ParityImpliedLevelTests
{
    private static readonly DateTimeOffset QuotedAt = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Expiry = new(2026, 12, 29);

    private static OptionQuoteUpdate Quoted(decimal strike, QuotedOptionRight right, decimal? bid, decimal? ask, int secondsLater = 0)
    {
        var at = QuotedAt.AddSeconds(secondsLater);
        return new OptionQuoteUpdate("SPX", Expiry, "alpaca", at, new ListedOptionQuote($"{strike}{right}", strike, right, bid, ask, null, null, QuotedAt: at));
    }

    private static OptionQuoteUpdate[] PairAt(decimal strike, decimal level, int secondsLater = 0)
    {
        var call = Math.Max(level - strike, 0) + 10;
        var put = call - level + strike;
        return [Quoted(strike, QuotedOptionRight.Call, call - 1, call + 1), Quoted(strike, QuotedOptionRight.Put, put - 1, put + 1, secondsLater)];
    }

    [Fact]
    public void The_level_is_the_median_of_the_strikes_nearest_the_money_stamped_with_their_latest_quote()
    {
        OptionQuoteUpdate[] chain = [.. PairAt(7_380, 7_401), .. PairAt(7_390, 7_402), .. PairAt(7_400, 7_403, 4), .. PairAt(7_410, 7_404), .. PairAt(7_420, 7_405), .. PairAt(6_000, 7_900, 60), .. PairAt(9_000, 7_000, 60)];

        ParityImpliedLevel.Of(chain).ShouldBe(new ParityImpliedLevel(7_403, QuotedAt.AddSeconds(4)));
    }

    [Fact]
    public void Three_strikes_quoted_on_both_sides_are_needed()
    {
        OptionQuoteUpdate[] two = [.. PairAt(7_390, 7_400), .. PairAt(7_400, 7_400)];

        ParityImpliedLevel.Of(two).ShouldBeNull();
        ParityImpliedLevel.Of([.. two, Quoted(7_410, QuotedOptionRight.Call, 5, 6)]).ShouldBeNull();
        ParityImpliedLevel.Of([.. two, Quoted(7_410, QuotedOptionRight.Call, null, 6), Quoted(7_410, QuotedOptionRight.Put, 5, 6)]).ShouldBeNull();
        ParityImpliedLevel.Of([.. two, Quoted(7_410, QuotedOptionRight.Call, 5, null), Quoted(7_410, QuotedOptionRight.Put, 5, 6)]).ShouldBeNull();
        ParityImpliedLevel.Of([.. two, Quoted(7_410, QuotedOptionRight.Call, 7, 6), Quoted(7_410, QuotedOptionRight.Put, 5, 6)]).ShouldBeNull();
        ParityImpliedLevel.Of([.. two, .. PairAt(7_410, 7_400)]).ShouldNotBeNull().Price.ShouldBe(7_400);
    }
}
