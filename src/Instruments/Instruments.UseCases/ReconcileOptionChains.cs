using Instruments.Entities;

namespace Instruments.UseCases;

public sealed class ReconcileOptionChains(
    IEnumerable<IOptionChainCatalog> catalogs,
    ListOptionChain listOptionChain,
    IOptionContractRepository repository,
    IOptionContractListingNotifier notifier,
    IInstrumentsUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<OptionChainReconciliationSummary> ExecuteAsync(CancellationToken cancellationToken)
    {
        var offering = await CollectVenueOfferingAsync(cancellationToken);
        var listedChains = 0;
        var revisedChains = 0;
        var totals = new OptionChainRevision(0, 0, 0, 0);
        foreach (var offeredChain in offering.Chains)
        {
            var chainKey = new OptionChainKey(offeredChain.UnderlyingSymbol, offeredChain.ExpiryDate);
            var listedContracts = await repository.LoadChainForRevisionAsync(chainKey, cancellationToken);
            if (listedContracts.Count == 0)
            {
                listedChains += (await listOptionChain.ExecuteAsync(offeredChain, cancellationToken)).IsAccepted ? 1 : 0;
                continue;
            }

            var revision = Revise(chainKey, listedContracts, offeredChain, offering.AnsweringVenues);
            if (!revision.ChangedAnything)
            {
                continue;
            }

            notifier.NotifyChainRevised(chainKey, revision);
            await unitOfWork.CommitAsync(cancellationToken);
            revisedChains++;
            totals = new OptionChainRevision(
                totals.AddedContracts + revision.AddedContracts,
                totals.ListedOnVenues + revision.ListedOnVenues,
                totals.RevisedListings + revision.RevisedListings,
                totals.DelistedListings + revision.DelistedListings);
        }

        return new OptionChainReconciliationSummary(
            listedChains,
            revisedChains,
            totals.AddedContracts,
            totals.ListedOnVenues,
            totals.RevisedListings,
            totals.DelistedListings,
            offering.UnavailableVenues);
    }

    private OptionChainRevision Revise(
        OptionChainKey chainKey,
        IReadOnlyList<OptionContract> listedContracts,
        ListOptionChainCommand offeredChain,
        IReadOnlySet<string> answeringVenues)
    {
        var now = timeProvider.GetUtcNow();
        var addedContracts = OptionChainListing.ListMissingStrikes(chainKey, listedContracts, offeredChain.Strikes, now);
        repository.AddRange(addedContracts);
        var changes = new List<VenueListingChange>();
        var venueOptions = offeredChain.VenueOptions ?? [];
        foreach (var contract in listedContracts.Concat(addedContracts))
        {
            var offeredListings = venueOptions
                .Where(option => option.Strike == contract.Strike && option.Right == contract.Right)
                .Select(option => option.Listing)
                .ToList();
            changes.AddRange(offeredListings.Select(contract.ReconcileVenueListing));
            var vanishedListings = contract.VenueListings
                .Where(listing => listing.IsActive && answeringVenues.Contains(listing.Venue) && !offeredListings.Exists(listing.IsSameListingAs))
                .ToList();
            changes.AddRange(vanishedListings.Select(listing => contract.Delist(listing, now)));
        }

        return new OptionChainRevision(
            addedContracts.Count,
            changes.Count(change => change is VenueListingChange.Listed or VenueListingChange.Relisted),
            changes.Count(change => change == VenueListingChange.Revised),
            changes.Count(change => change == VenueListingChange.Delisted));
    }

    private async Task<VenueOffering> CollectVenueOfferingAsync(CancellationToken cancellationToken)
    {
        var offeredByChain = new Dictionary<(string UnderlyingSymbol, DateOnly ExpiryDate), (SortedSet<decimal> Strikes, List<ListedVenueOption> VenueOptions)>();
        var answeringVenues = new HashSet<string>(StringComparer.Ordinal);
        var unavailableVenues = new List<string>();
        foreach (var catalog in catalogs)
        {
            try
            {
                await foreach (var venueChain in catalog.ListAvailableChainsAsync(cancellationToken))
                {
                    var chain = (OptionChainListing.NormalizeUnderlyingSymbol(venueChain.UnderlyingSymbol), venueChain.ExpiryDate);
                    if (!offeredByChain.TryGetValue(chain, out var offered))
                    {
                        offered = ([], []);
                        offeredByChain[chain] = offered;
                    }

                    offered.Strikes.UnionWith(venueChain.Strikes);
                    offered.VenueOptions.AddRange(venueChain.VenueOptions ?? []);
                }

                answeringVenues.Add(catalog.VenueName);
            }
            catch (Exception exception) when (exception is VenueCatalogUnavailableException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                unavailableVenues.Add(catalog.VenueName);
            }
        }

        var chains = offeredByChain
            .OrderBy(chain => chain.Key.UnderlyingSymbol, StringComparer.Ordinal)
            .ThenBy(chain => chain.Key.ExpiryDate)
            .Select(chain => new ListOptionChainCommand(chain.Key.UnderlyingSymbol, chain.Key.ExpiryDate, [.. chain.Value.Strikes], chain.Value.VenueOptions))
            .ToList();
        return new VenueOffering(chains, answeringVenues, unavailableVenues);
    }

    private sealed record VenueOffering(IReadOnlyList<ListOptionChainCommand> Chains, IReadOnlySet<string> AnsweringVenues, IReadOnlyList<string> UnavailableVenues);
}
