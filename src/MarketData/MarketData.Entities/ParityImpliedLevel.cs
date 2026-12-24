namespace MarketData.Entities;

public readonly record struct ParityImpliedLevel(decimal Price, DateTimeOffset QuotedAt)
{
    public const int MinimumStrikes = 3;
    public const int StrikesNearestTheMoney = 5;

    public static ParityImpliedLevel? Of(IEnumerable<OptionQuoteUpdate> chain)
    {
        var nearestTheMoney = chain
            .Where(update => update.Quote is { BidPrice: > 0, AskPrice: > 0 } quote && quote.AskPrice >= quote.BidPrice)
            .GroupBy(update => update.Quote.Strike)
            .Select(LevelAtTheStrike)
            .OfType<StrikeLevel>()
            .OrderBy(level => Math.Abs(level.Price - level.Strike))
            .Take(StrikesNearestTheMoney)
            .OrderBy(level => level.Price)
            .ToArray();
        return nearestTheMoney.Length < MinimumStrikes
            ? null
            : new ParityImpliedLevel(nearestTheMoney[nearestTheMoney.Length / 2].Price, nearestTheMoney.Max(level => level.QuotedAt));
    }

    private static StrikeLevel? LevelAtTheStrike(IGrouping<decimal, OptionQuoteUpdate> strike)
    {
        var call = strike.FirstOrDefault(update => update.Quote.Right == QuotedOptionRight.Call);
        var put = strike.FirstOrDefault(update => update.Quote.Right == QuotedOptionRight.Put);
        return call is null || put is null
            ? null
            : new StrikeLevel(strike.Key, strike.Key + MidOf(call.Quote) - MidOf(put.Quote), VenueTimeOrder.Later(call.QuotedAt, put.QuotedAt));
    }

    private static decimal MidOf(ListedOptionQuote quote) => (quote.BidPrice.GetValueOrDefault() + quote.AskPrice.GetValueOrDefault()) / 2;

    private readonly record struct StrikeLevel(decimal Strike, decimal Price, DateTimeOffset QuotedAt);
}
