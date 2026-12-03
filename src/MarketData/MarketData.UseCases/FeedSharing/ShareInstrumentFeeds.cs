using MarketData.Entities;

namespace MarketData.UseCases.FeedSharing;

public sealed class ShareInstrumentFeeds(
    IInstrumentFeedClaims claims,
    IInstrumentFeedCatalog catalog,
    FeederPair ownPair,
    FeedSharingRules rules,
    TimeProvider timeProvider) : IRelayRoundEnd
{
    private readonly RelayRoundHistory history = new(rules);
    private readonly Dictionary<InstrumentFeed, DateTimeOffset> heldSince = [];
    private readonly Dictionary<InstrumentFeed, DateTimeOffset> handingOverUntil = [];
    private DateTimeOffset? lastRenewal;
    private bool hasReachedClaims;
    private bool hadSomethingToTake;
    private DateTimeOffset nextFullReadAt = DateTimeOffset.MinValue;
    private IReadOnlyList<ListedInstrumentFeed>? catalogued;
    private InstrumentFeed[] claimOrder = [];
    private Dictionary<InstrumentFeed, int> listedContracts = [];
    private HashSet<string> splitUnderlyings = [];

    public AssignedInstrumentFeeds Assigned { get; } = new();

    public FeederPair Pair => ownPair;

    public async Task FinishRoundAsync(DateTimeOffset roundStartedAt, CancellationToken cancellationToken)
    {
        var overran = rules.OverranRound(roundStartedAt, timeProvider.GetUtcNow());
        history.Record(overran);
        if (hasReachedClaims && !hadSomethingToTake && timeProvider.GetUtcNow() < nextFullReadAt)
        {
            return;
        }

        IReadOnlyList<ListedInstrumentFeed> listed;
        try
        {
            listed = await catalog.ListAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        Catalogue(listed);
        try
        {
            await ShareAsync(listed, roundStartedAt, overran, cancellationToken);
            hasReachedClaims = true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (!hasReachedClaims)
            {
                Assigned.Replace(listed.Select(feed => feed.Feed), splitUnderlyings);
            }
        }
    }

    private async Task ShareAsync(IReadOnlyList<ListedInstrumentFeed> listed, DateTimeOffset roundStartedAt, bool overran, CancellationToken cancellationToken)
    {
        var claimed = await claims.ReadAsync([.. listed.Select(feed => feed.Feed)], cancellationToken);
        hadSomethingToTake = claimed.Count < listed.Count || claimed.Values.Any(claim => claim.IsOffered && claim.Owner != ownPair);
        nextFullReadAt = timeProvider.GetUtcNow() + rules.RenewalInterval;
        var owned = claimed.Where(claim => claim.Value.Owner == ownPair).ToDictionary(claim => claim.Key, claim => claim.Value);
        if (!overran)
        {
            await TakeWhileTheRoundLastsAsync(claimed, owned, roundStartedAt + rules.RoundInterval, cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        if (lastRenewal is not { } renewedAt || now - renewedAt >= rules.RenewalInterval)
        {
            await claims.RenewAsync([.. owned.Keys], ownPair, rules.Lease, cancellationToken);
            lastRenewal = now;
        }

        FollowOwnership(owned.Keys, now);
        HeldFeed[] held = [.. owned.Select(claim => new HeldFeed(new ListedInstrumentFeed(claim.Key, listedContracts.GetValueOrDefault(claim.Key)), heldSince[claim.Key], claim.Value.IsOffered))];
        if (history.FeedToOffer(held, now) is { } offered && await claims.OfferAsync(offered.Feed, ownPair, cancellationToken))
        {
            history.RecordOffer(now);
        }

        Assigned.Replace(owned.Keys.Concat(handingOverUntil.Keys), splitUnderlyings);
    }

    private async Task TakeWhileTheRoundLastsAsync(
        IReadOnlyDictionary<InstrumentFeed, FeedClaim> claimed,
        Dictionary<InstrumentFeed, FeedClaim> owned,
        DateTimeOffset roundEndsAt,
        CancellationToken cancellationToken)
    {
        var taken = 0;
        foreach (var feed in claimOrder)
        {
            if (taken == rules.MostClaimsPerRound || timeProvider.GetUtcNow() >= roundEndsAt)
            {
                return;
            }

            if (claimed.TryGetValue(feed, out var claim) && (claim.Owner == ownPair || !claim.IsOffered))
            {
                continue;
            }

            if (await claims.TryTakeAsync(feed, ownPair, rules.Lease, cancellationToken))
            {
                owned[feed] = new FeedClaim(ownPair, IsOffered: false);
                taken++;
            }
        }
    }

    private void FollowOwnership(IEnumerable<InstrumentFeed> owned, DateTimeOffset now)
    {
        var ownedNow = owned.ToHashSet();
        foreach (var feed in ownedNow)
        {
            heldSince.TryAdd(feed, now);
        }

        foreach (var lost in heldSince.Keys.Where(feed => !ownedNow.Contains(feed)).ToArray())
        {
            heldSince.Remove(lost);
            handingOverUntil[lost] = now + rules.HandOverOverlap;
        }

        foreach (var handedOver in handingOverUntil.Where(handOver => handOver.Value <= now).Select(handOver => handOver.Key).ToArray())
        {
            handingOverUntil.Remove(handedOver);
        }
    }

    private void Catalogue(IReadOnlyList<ListedInstrumentFeed> listed)
    {
        if (ReferenceEquals(listed, catalogued))
        {
            return;
        }

        catalogued = listed;
        claimOrder = [.. listed.OrderByDescending(feed => feed.ListedContracts).ThenBy(feed => feed.Feed.Key, StringComparer.Ordinal).Select(feed => feed.Feed)];
        listedContracts = listed.ToDictionary(feed => feed.Feed, feed => feed.ListedContracts);
        splitUnderlyings = [.. listed.Where(feed => feed.Feed.ExpiryDate is not null).Select(feed => feed.Feed.UnderlyingSymbol)];
    }
}
