using Instruments.Entities;

namespace Instruments.UseCases;

public sealed record ListOptionChainCommand(
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    IReadOnlyCollection<decimal> Strikes,
    IReadOnlyCollection<ListedVenueOption>? VenueOptions = null);
