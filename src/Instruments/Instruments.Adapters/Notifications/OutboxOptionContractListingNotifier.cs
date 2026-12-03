using Instruments.Contracts;
using Instruments.Entities;
using Instruments.UseCases;
using Messaging.Outbox;

namespace Instruments.Adapters.Notifications;

public sealed class OutboxOptionContractListingNotifier(IOutbox outbox, TimeProvider timeProvider) : IOptionContractListingNotifier
{
    public void NotifyChainListed(OptionChainKey chainKey, IReadOnlyList<OptionContract> contracts) =>
        outbox.Enqueue(
            InstrumentsTopics.OptionChainListed,
            chainKey.UnderlyingSymbol,
            new OptionChainListed(chainKey.UnderlyingSymbol, chainKey.ExpiryDate, contracts.Count, contracts[0].ListedAt));

    public void NotifyChainRevised(OptionChainKey chainKey, OptionChainRevision revision) =>
        outbox.Enqueue(
            InstrumentsTopics.OptionChainRevised,
            chainKey.UnderlyingSymbol,
            new OptionChainRevised(
                chainKey.UnderlyingSymbol,
                chainKey.ExpiryDate,
                revision.AddedContracts,
                revision.ListedOnVenues,
                revision.RevisedListings,
                revision.DelistedListings,
                timeProvider.GetUtcNow()));
}
