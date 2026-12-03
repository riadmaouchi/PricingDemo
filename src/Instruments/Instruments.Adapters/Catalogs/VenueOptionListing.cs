using Instruments.Entities;
using Instruments.UseCases;

namespace Instruments.Adapters.Catalogs;

public sealed record VenueOptionListing(string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, OptionRight Right, VenueListing Listing)
{
    public static DateOnly ExpiryDateFromUnixMilliseconds(long unixMilliseconds) =>
        DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).UtcDateTime);

    public static IEnumerable<ListOptionChainCommand> GroupIntoChains(IEnumerable<VenueOptionListing> listings) =>
        listings
            .GroupBy(listing => (listing.UnderlyingSymbol, listing.ExpiryDate))
            .Select(chain => new ListOptionChainCommand(
                chain.Key.UnderlyingSymbol,
                chain.Key.ExpiryDate,
                [.. chain.Select(listing => listing.Strike).Distinct()],
                [.. chain.Select(listing => new ListedVenueOption(listing.Strike, listing.Right, listing.Listing))]));
}
