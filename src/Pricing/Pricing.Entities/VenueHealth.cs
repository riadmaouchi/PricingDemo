namespace Pricing.Entities;

public sealed record VenueHealth(
    string Venue,
    double SpotPrice,
    DateTimeOffset? SpotQuotedAt,
    bool IsSpotFresh,
    DateTimeOffset? OptionsQuotedAt,
    int QuotedExpiries,
    bool AreOptionsFresh);

public readonly record struct VenueChainQuotedAt(string Venue, DateOnly ExpiryDate, DateTimeOffset QuotedAt);

public static class VenueHealthBoard
{
    public static IReadOnlyList<VenueHealth> Of(
        IEnumerable<VenueSpotQuote> spots,
        IEnumerable<VenueChainQuotedAt> optionChains,
        DateTimeOffset now,
        TimeSpan spotStalenessThreshold,
        TimeSpan optionStalenessThreshold)
    {
        var spotByVenue = spots.ToDictionary(spot => spot.Venue, StringComparer.Ordinal);
        var chainsByVenue = optionChains.GroupBy(chain => chain.Venue, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        return
        [
            .. spotByVenue.Keys.Union(chainsByVenue.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(venue =>
            {
                var hasSpot = spotByVenue.TryGetValue(venue, out var spot);
                var chains = chainsByVenue.GetValueOrDefault(venue, []);
                DateTimeOffset? optionsQuotedAt = chains.Length == 0 ? null : chains.Max(chain => chain.QuotedAt);
                return new VenueHealth(
                    venue,
                    hasSpot ? spot.Price : double.NaN,
                    hasSpot ? spot.QuotedAt : null,
                    hasSpot && now - spot.QuotedAt <= spotStalenessThreshold,
                    optionsQuotedAt,
                    chains.Select(chain => chain.ExpiryDate).Distinct().Count(),
                    optionsQuotedAt is { } quotedAt && now - quotedAt <= optionStalenessThreshold);
            }),
        ];
    }
}
