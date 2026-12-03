namespace Instruments.Contracts;

public sealed record OptionContractDescription(
    Guid OptionId,
    string Symbol,
    string UnderlyingSymbol,
    OptionRightDescription Right,
    decimal Strike,
    DateOnly ExpiryDate,
    IReadOnlyList<VenueListingDescription> VenueListings);
