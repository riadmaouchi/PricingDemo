namespace Instruments.Contracts;

public sealed record VenueListingDescription(
    string Venue,
    string VenueSymbol,
    string PremiumCurrency,
    decimal ContractMultiplier,
    decimal MinimumQuantity,
    decimal BaseTickSize,
    IReadOnlyList<TickSizeStepDescription> TickSizeSteps,
    DateTimeOffset? DelistedAt);
