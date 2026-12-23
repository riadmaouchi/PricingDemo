namespace Pricing.Entities;

public readonly record struct VenueTradedVolume(
    string Venue,
    DateTimeOffset StartsAt,
    double Volume,
    double Low,
    double High,
    double VolumeWeightedPrice,
    int TradeCount);

public sealed class RecentTradedVolume(TimeSpan kept)
{
    public static readonly TimeSpan LatestAcceptedAhead = TimeSpan.FromSeconds(1);

    private readonly Dictionary<(string Venue, DateTimeOffset StartsAt), VenueTradedVolume> seconds = [];

    public bool Record(VenueTradedVolume second, DateTimeOffset now)
    {
        Forget(now);
        if (!IsReadable(second) || second.StartsAt < now - kept || second.StartsAt > now + LatestAcceptedAhead)
        {
            return false;
        }

        var key = (second.Venue, second.StartsAt);
        if (seconds.TryGetValue(key, out var known) && known.Volume >= second.Volume)
        {
            return false;
        }

        seconds[key] = second;
        return true;
    }

    public IReadOnlyList<VenueTradedVolume> Since(DateTimeOffset from, DateTimeOffset now)
    {
        Forget(now);
        return
        [
            .. seconds.Values
                .Where(second => second.StartsAt >= from)
                .OrderBy(second => second.StartsAt)
                .ThenBy(second => second.Venue, StringComparer.Ordinal),
        ];
    }

    private void Forget(DateTimeOffset now)
    {
        foreach (var key in seconds.Keys.Where(key => key.StartsAt < now - kept).ToList())
        {
            seconds.Remove(key);
        }
    }

    private static bool IsReadable(VenueTradedVolume second) =>
        !string.IsNullOrWhiteSpace(second.Venue)
        && double.IsFinite(second.Volume) && second.Volume > 0
        && double.IsFinite(second.Low) && second.Low > 0
        && double.IsFinite(second.High) && second.High >= second.Low
        && double.IsFinite(second.VolumeWeightedPrice) && second.VolumeWeightedPrice >= second.Low && second.VolumeWeightedPrice <= second.High
        && second.TradeCount > 0;
}
