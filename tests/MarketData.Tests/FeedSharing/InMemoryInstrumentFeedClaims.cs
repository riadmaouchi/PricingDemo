using MarketData.Entities;
using MarketData.UseCases.FeedSharing;

namespace MarketData.Tests.FeedSharing;

public sealed class InMemoryInstrumentFeedClaims(TimeProvider timeProvider) : IInstrumentFeedClaims
{
    private readonly Dictionary<InstrumentFeed, (FeederPair Owner, bool IsOffered, DateTimeOffset ExpiresAt)> claims = [];
    private readonly Dictionary<InstrumentFeed, FeederPair> lastOwners = [];
    private readonly object gate = new();

    public bool IsReachable { get; set; } = true;

    public Dictionary<InstrumentFeed, int> MovesByFeed { get; } = [];

    public IReadOnlyDictionary<InstrumentFeed, FeederPair> Owners
    {
        get
        {
            lock (gate)
            {
                return claims.Where(claim => IsLive(claim.Value.ExpiresAt)).ToDictionary(claim => claim.Key, claim => claim.Value.Owner);
            }
        }
    }

    public Task<IReadOnlyDictionary<InstrumentFeed, FeedClaim>> ReadAsync(IReadOnlyList<InstrumentFeed> feeds, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            ThrowWhenUnreachable();
            var read = new Dictionary<InstrumentFeed, FeedClaim>();
            foreach (var feed in feeds)
            {
                if (claims.TryGetValue(feed, out var claim) && IsLive(claim.ExpiresAt))
                {
                    read[feed] = new FeedClaim(claim.Owner, claim.IsOffered);
                }
            }

            return Task.FromResult<IReadOnlyDictionary<InstrumentFeed, FeedClaim>>(read);
        }
    }

    public Task<bool> TryTakeAsync(InstrumentFeed feed, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            ThrowWhenUnreachable();
            var isTakeable = !claims.TryGetValue(feed, out var claim) || !IsLive(claim.ExpiresAt) || (claim.IsOffered && claim.Owner != pair);
            if (isTakeable)
            {
                claims[feed] = (pair, false, timeProvider.GetUtcNow() + lease);
                if (lastOwners.TryGetValue(feed, out var previous) && previous != pair)
                {
                    MovesByFeed[feed] = MovesByFeed.GetValueOrDefault(feed) + 1;
                }

                lastOwners[feed] = pair;
            }

            return Task.FromResult(isTakeable);
        }
    }

    public Task RenewAsync(IReadOnlyCollection<InstrumentFeed> feeds, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            ThrowWhenUnreachable();
            foreach (var feed in feeds)
            {
                if (claims.TryGetValue(feed, out var claim) && IsLive(claim.ExpiresAt) && claim.Owner == pair)
                {
                    claims[feed] = claim with { ExpiresAt = timeProvider.GetUtcNow() + lease };
                }
            }

            return Task.CompletedTask;
        }
    }

    public Task<bool> OfferAsync(InstrumentFeed feed, FeederPair pair, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            ThrowWhenUnreachable();
            var isOffered = claims.TryGetValue(feed, out var claim) && IsLive(claim.ExpiresAt) && claim.Owner == pair && !claim.IsOffered;
            if (isOffered)
            {
                claims[feed] = claim with { IsOffered = true };
            }

            return Task.FromResult(isOffered);
        }
    }

    private bool IsLive(DateTimeOffset expiresAt) => expiresAt > timeProvider.GetUtcNow();

    private void ThrowWhenUnreachable()
    {
        if (!IsReachable)
        {
            throw new IOException("The claim store does not answer.");
        }
    }
}
