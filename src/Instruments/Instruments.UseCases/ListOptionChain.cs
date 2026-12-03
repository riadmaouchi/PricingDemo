using Instruments.Entities;

namespace Instruments.UseCases;

public sealed class ListOptionChain(
    IOptionContractRepository repository,
    IOptionContractListingNotifier notifier,
    IInstrumentsUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<OptionChainListing> ExecuteAsync(ListOptionChainCommand command, CancellationToken cancellationToken)
    {
        var listing = OptionChainListing.ListCallsAndPuts(command.UnderlyingSymbol, command.ExpiryDate, command.Strikes, command.VenueOptions ?? [], timeProvider.GetUtcNow());
        if (!listing.IsAccepted)
        {
            return listing;
        }

        var chainKey = new OptionChainKey(OptionChainListing.NormalizeUnderlyingSymbol(command.UnderlyingSymbol), command.ExpiryDate);
        if (await repository.ChainExistsAsync(chainKey, cancellationToken))
        {
            return OptionChainListing.Rejected(OptionContractRejection.ChainAlreadyListed);
        }

        repository.AddRange(listing.Contracts);
        notifier.NotifyChainListed(chainKey, listing.Contracts);
        try
        {
            await unitOfWork.CommitAsync(cancellationToken);
        }
        catch (ConcurrentListingException)
        {
            return OptionChainListing.Rejected(OptionContractRejection.ChainAlreadyListed);
        }

        return listing;
    }
}
