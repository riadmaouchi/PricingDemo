namespace Instruments.Contracts;

public sealed record OptionChainRevised(
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    int AddedContracts,
    int ListedOnVenues,
    int RevisedListings,
    int DelistedListings,
    DateTimeOffset RevisedAt);
