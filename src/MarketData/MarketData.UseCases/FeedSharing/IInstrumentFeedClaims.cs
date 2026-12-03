using MarketData.Entities;

namespace MarketData.UseCases.FeedSharing;

public interface IInstrumentFeedClaims
{
    Task<IReadOnlyDictionary<InstrumentFeed, FeedClaim>> ReadAsync(IReadOnlyList<InstrumentFeed> feeds, CancellationToken cancellationToken);

    Task<bool> TryTakeAsync(InstrumentFeed feed, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken);

    Task RenewAsync(IReadOnlyCollection<InstrumentFeed> feeds, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken);

    Task<bool> OfferAsync(InstrumentFeed feed, FeederPair pair, CancellationToken cancellationToken);
}

public interface IInstrumentFeedCatalog
{
    Task<IReadOnlyList<ListedInstrumentFeed>> ListAsync(CancellationToken cancellationToken);
}
