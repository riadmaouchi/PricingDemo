namespace Instruments.Entities;

public sealed record VenueListing(
    string Venue,
    string VenueSymbol,
    string PremiumCurrency,
    decimal ContractMultiplier,
    decimal MinimumQuantity,
    TickSizeSchedule TickSizes,
    DateTimeOffset? DelistedAt = null)
{
    public bool IsActive => DelistedAt is null;

    public bool IsSameListingAs(VenueListing other) => Venue == other.Venue && VenueSymbol == other.VenueSymbol;

    public bool HasSameTradingTermsAs(VenueListing other) =>
        VenueSymbol == other.VenueSymbol
        && PremiumCurrency == other.PremiumCurrency
        && ContractMultiplier == other.ContractMultiplier
        && MinimumQuantity == other.MinimumQuantity
        && TickSizes.Equals(other.TickSizes);
}
