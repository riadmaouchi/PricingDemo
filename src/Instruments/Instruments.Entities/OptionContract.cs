using System.Globalization;

namespace Instruments.Entities;

public sealed class OptionContract
{
    private readonly List<VenueListing> venueListings = [];

    private OptionContract(Guid id, string underlyingSymbol, OptionRight right, decimal strike, DateOnly expiryDate, DateTimeOffset listedAt)
    {
        Id = id;
        UnderlyingSymbol = underlyingSymbol;
        Right = right;
        Strike = strike;
        ExpiryDate = expiryDate;
        ListedAt = listedAt;
        Symbol = BuildSymbol(underlyingSymbol, expiryDate, right, strike);
    }

    public Guid Id { get; }

    public string Symbol { get; }

    public string UnderlyingSymbol { get; }

    public OptionRight Right { get; }

    public decimal Strike { get; }

    public DateOnly ExpiryDate { get; }

    public DateTimeOffset ListedAt { get; }

    public IReadOnlyList<VenueListing> VenueListings => venueListings;

    public void ListOnVenue(VenueListing listing)
    {
        if (venueListings.Exists(existing => existing.IsSameListingAs(listing)))
        {
            return;
        }

        venueListings.Add(listing);
    }

    public VenueListingChange ReconcileVenueListing(VenueListing currentListing)
    {
        var index = venueListings.FindIndex(existing => existing.IsSameListingAs(currentListing));
        if (index < 0)
        {
            venueListings.Add(currentListing with { DelistedAt = null });
            return VenueListingChange.Listed;
        }

        var existing = venueListings[index];
        if (existing.IsActive && existing.HasSameTradingTermsAs(currentListing))
        {
            return VenueListingChange.Unchanged;
        }

        venueListings[index] = currentListing with { DelistedAt = null };
        return existing.IsActive ? VenueListingChange.Revised : VenueListingChange.Relisted;
    }

    public VenueListingChange Delist(VenueListing listing, DateTimeOffset delistedAt)
    {
        var index = venueListings.FindIndex(existing => existing.IsSameListingAs(listing) && existing.IsActive);
        if (index < 0)
        {
            return VenueListingChange.Unchanged;
        }

        venueListings[index] = venueListings[index] with { DelistedAt = delistedAt };
        return VenueListingChange.Delisted;
    }

    internal static OptionContract CreateListed(string normalizedUnderlyingSymbol, OptionRight right, decimal strike, DateOnly expiryDate, DateTimeOffset listedAt) =>
        new(Guid.CreateVersion7(listedAt), normalizedUnderlyingSymbol, right, strike, expiryDate, listedAt);

    public static string BuildSymbol(string underlyingSymbol, DateOnly expiryDate, OptionRight right, decimal strike) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{underlyingSymbol}-{expiryDate:yyyyMMdd}-{(right == OptionRight.Call ? 'C' : 'P')}-{strike:0.####}");
}
