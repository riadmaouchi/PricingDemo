namespace MarketHistory.Entities;

public sealed record OptionMid(decimal Strike, string Right, decimal Price, int Venues)
{
    public static readonly TimeSpan OldestQuote = TimeSpan.FromMinutes(5);

    public static IReadOnlyList<OptionMid> Of(IEnumerable<RecordedOptionQuote> latestOfEachVenue) =>
    [
        .. latestOfEachVenue
            .GroupBy(quote => (quote.Strike, quote.Right), quote => VenueMidOf(quote))
            .Select(option => (option.Key.Strike, option.Key.Right, Mids: option.OfType<decimal>().Order().ToArray()))
            .Where(option => option.Mids.Length > 0)
            .OrderBy(option => option.Strike)
            .ThenBy(option => option.Right, StringComparer.Ordinal)
            .Select(option => new OptionMid(option.Strike, option.Right, MedianOf(option.Mids), option.Mids.Length)),
    ];

    private static decimal? VenueMidOf(RecordedOptionQuote quote) =>
        quote is { BidPrice: { } bid and > 0, AskPrice: { } ask } && ask >= bid ? (bid + ask) / 2 : null;

    private static decimal MedianOf(decimal[] ordered) =>
        (ordered[(ordered.Length - 1) / 2] + ordered[ordered.Length / 2]) / 2;
}
