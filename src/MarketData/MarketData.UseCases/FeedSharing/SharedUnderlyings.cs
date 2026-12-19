using MarketData.Entities;

namespace MarketData.UseCases.FeedSharing;

public sealed class SharedUnderlyings(AssignedInstrumentFeeds assigned) : IRelayedUnderlyings
{
    public long Version => assigned.Snapshot.Version;

    public IReadOnlyList<string> CurrentOptionUnderlyings() => [.. assigned.Current.Select(feed => feed.UnderlyingSymbol).Distinct().Order(StringComparer.Ordinal)];

    public IReadOnlyList<string> CurrentSpotUnderlyings() => [.. assigned.Current.Where(feed => feed.CarriesTheSpot).Select(feed => feed.UnderlyingSymbol).Order(StringComparer.Ordinal)];

    public bool RelaysChain(string underlyingSymbol, DateOnly expiryDate)
    {
        var (feeds, split, _) = assigned.Snapshot;
        return feeds.Contains(new InstrumentFeed(underlyingSymbol, expiryDate))
            || (feeds.Contains(new InstrumentFeed(underlyingSymbol)) && !split.Contains(underlyingSymbol));
    }

    public Task ChangedAfter(long version) => assigned.ChangedAfter(version);
}
