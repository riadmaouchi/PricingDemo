using System.Globalization;

namespace MarketData.Entities;

public readonly record struct InstrumentFeed(string UnderlyingSymbol, DateOnly? ExpiryDate = null)
{
    public string Key => ExpiryDate is { } expiry
        ? string.Create(CultureInfo.InvariantCulture, $"{UnderlyingSymbol}:{expiry:yyyy-MM-dd}")
        : UnderlyingSymbol;

    public bool CarriesTheSpot => ExpiryDate is null;
}

public readonly record struct ListedExpiry(string UnderlyingSymbol, DateOnly ExpiryDate, int ListedContracts);

public readonly record struct ListedInstrumentFeed(InstrumentFeed Feed, int ListedContracts);

public static class InstrumentFeedSplitting
{
    public static IReadOnlyList<ListedInstrumentFeed> FeedsOf(IEnumerable<ListedExpiry> listings, int largestUnsplitUnderlying) =>
    [
        .. listings
            .GroupBy(listing => listing.UnderlyingSymbol)
            .SelectMany(underlying => FeedsOfUnderlying(underlying.Key, [.. underlying], largestUnsplitUnderlying))
            .OrderBy(feed => feed.Feed.Key, StringComparer.Ordinal),
    ];

    private static IEnumerable<ListedInstrumentFeed> FeedsOfUnderlying(string underlyingSymbol, IReadOnlyList<ListedExpiry> expiries, int largestUnsplitUnderlying)
    {
        var listedContracts = expiries.Sum(listing => listing.ListedContracts);
        if (listedContracts <= largestUnsplitUnderlying)
        {
            return [new ListedInstrumentFeed(new InstrumentFeed(underlyingSymbol), listedContracts)];
        }

        return
        [
            new ListedInstrumentFeed(new InstrumentFeed(underlyingSymbol), 0),
            .. expiries.Select(listing => new ListedInstrumentFeed(new InstrumentFeed(underlyingSymbol, listing.ExpiryDate), listing.ListedContracts)),
        ];
    }
}

public readonly record struct FeederPair(int Number)
{
    public static FeederPair OfReplica(int ordinal) =>
        ordinal >= 0 ? new FeederPair(ordinal / 2) : throw new ArgumentOutOfRangeException(nameof(ordinal), ordinal, "A replica ordinal is never negative.");
}

public readonly record struct FeedClaim(FeederPair Owner, bool IsOffered);
