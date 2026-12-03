namespace Instruments.UseCases;

public sealed record OptionChainReconciliationSummary(
    int ListedChains,
    int RevisedChains,
    int AddedContracts,
    int ListedOnVenues,
    int RevisedListings,
    int DelistedListings,
    IReadOnlyList<string> UnavailableVenues);
