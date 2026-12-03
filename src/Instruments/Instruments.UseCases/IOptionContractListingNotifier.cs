using Instruments.Entities;

namespace Instruments.UseCases;

public interface IOptionContractListingNotifier
{
    void NotifyChainListed(OptionChainKey chainKey, IReadOnlyList<OptionContract> contracts);

    void NotifyChainRevised(OptionChainKey chainKey, OptionChainRevision revision);
}
