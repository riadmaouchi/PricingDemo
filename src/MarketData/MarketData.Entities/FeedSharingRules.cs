namespace MarketData.Entities;

public sealed record FeedSharingRules(
    TimeSpan RoundInterval,
    TimeSpan Lease,
    TimeSpan RenewalInterval,
    int MostClaimsPerRound,
    int OverrunsBeforeOffering,
    int RoundsWatched,
    TimeSpan PauseAfterOffering,
    TimeSpan SettlingTime,
    TimeSpan HandOverOverlap)
{
    public static readonly FeedSharingRules Default = new(
        RoundInterval: TimeSpan.FromMilliseconds(250),
        Lease: TimeSpan.FromSeconds(10),
        RenewalInterval: TimeSpan.FromSeconds(1),
        MostClaimsPerRound: 10,
        OverrunsBeforeOffering: 3,
        RoundsWatched: 4,
        PauseAfterOffering: TimeSpan.FromSeconds(30),
        SettlingTime: TimeSpan.FromMinutes(5),
        HandOverOverlap: TimeSpan.FromSeconds(5));

    public DateTimeOffset NextRoundAt(DateTimeOffset now) =>
        new(now.UtcTicks - (now.UtcTicks % RoundInterval.Ticks) + RoundInterval.Ticks, TimeSpan.Zero);

    public bool OverranRound(DateTimeOffset roundStartedAt, DateTimeOffset workFinishedAt) => workFinishedAt - roundStartedAt > RoundInterval;
}

public readonly record struct HeldFeed(ListedInstrumentFeed Listed, DateTimeOffset HeldSince, bool IsOffered);

public sealed class RelayRoundHistory(FeedSharingRules rules)
{
    private readonly Queue<bool> overruns = new();
    private DateTimeOffset? lastOfferedAt;

    public void Record(bool overran)
    {
        overruns.Enqueue(overran);
        while (overruns.Count > rules.RoundsWatched)
        {
            overruns.Dequeue();
        }
    }

    public bool IsOverloaded => overruns.Count(overran => overran) >= rules.OverrunsBeforeOffering;

    public ListedInstrumentFeed? FeedToOffer(IReadOnlyCollection<HeldFeed> held, DateTimeOffset now)
    {
        if (!IsOverloaded || held.Count < 2 || (lastOfferedAt is { } offeredAt && now - offeredAt < rules.PauseAfterOffering))
        {
            return null;
        }

        return held
            .Where(feed => !feed.IsOffered && now - feed.HeldSince >= rules.SettlingTime)
            .OrderByDescending(feed => feed.Listed.ListedContracts)
            .ThenBy(feed => feed.Listed.Feed.Key, StringComparer.Ordinal)
            .Select(feed => (ListedInstrumentFeed?)feed.Listed)
            .FirstOrDefault();
    }

    public void RecordOffer(DateTimeOffset offeredAt)
    {
        lastOfferedAt = offeredAt;
        overruns.Clear();
    }
}
