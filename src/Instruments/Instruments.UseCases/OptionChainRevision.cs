namespace Instruments.UseCases;

public sealed record OptionChainRevision(int AddedContracts, int ListedOnVenues, int RevisedListings, int DelistedListings)
{
    public bool ChangedAnything => AddedContracts + ListedOnVenues + RevisedListings + DelistedListings > 0;
}
