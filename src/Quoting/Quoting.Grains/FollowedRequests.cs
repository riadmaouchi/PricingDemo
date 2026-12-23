using Quoting.Contracts;

namespace Quoting.Grains;

public sealed class FollowedRequests
{
    public const string StreamingStatus = "Streaming";
    public const string PulledStatus = "Pulled";

    private readonly Dictionary<Guid, (QuoteStreamView View, DateTimeOffset RecordedAt)> views = [];
    private bool isDeskHalted;

    public IReadOnlyCollection<Guid> RequestIds => views.Keys;

    public IEnumerable<QuoteStreamView> Views => views.Values.Select(entry => entry.View);

    public static bool IsOpen(QuoteStreamView view) => view.Status is StreamingStatus or PulledStatus;

    public bool Follows(Guid requestId) => views.ContainsKey(requestId);

    public bool Record(QuoteStreamView view, DateTimeOffset recordedAt)
    {
        var isNew = !views.ContainsKey(view.RequestId);
        views[view.RequestId] = (view.WithActions(isDeskHalted), recordedAt);
        return isNew;
    }

    public bool FollowDeskHalt(bool halted)
    {
        if (halted == isDeskHalted)
        {
            return false;
        }

        isDeskHalted = halted;
        foreach (var (requestId, entry) in views.ToArray())
        {
            views[requestId] = (entry.View.WithActions(halted), entry.RecordedAt);
        }

        return true;
    }

    public void Forget(Guid requestId) => views.Remove(requestId);

    public Guid[] StreamingRequests() =>
        [.. views.Values.Where(entry => entry.View.Status == StreamingStatus).Select(entry => entry.View.RequestId)];

    public Guid[] OverdueAt(DateTimeOffset now, TimeSpan grace)
    {
        var overdueBefore = now - grace;
        return [.. views.Values.Where(entry => IsOpen(entry.View) && entry.View.ExpiresAt < overdueBefore).Select(entry => entry.View.RequestId)];
    }

    public int OpenStreamsOf(string clientId, DateTimeOffset now) =>
        views.Values.Count(entry => entry.View.ClientId == clientId && IsOpen(entry.View) && entry.View.ExpiresAt > now);

    public bool ForgetSettledBefore(DateTimeOffset threshold)
    {
        var settled = views.Where(entry => !IsOpen(entry.Value.View) && entry.Value.RecordedAt < threshold).Select(entry => entry.Key).ToArray();
        foreach (var requestId in settled)
        {
            views.Remove(requestId);
        }

        return settled.Length > 0;
    }

    public Dictionary<Guid, QuoteStreamView> Snapshot() => views.ToDictionary(entry => entry.Key, entry => entry.Value.View);

    public BlotterChanges ChangesSince(IReadOnlyDictionary<Guid, QuoteStreamView>? seen) =>
        seen is null
            ? new BlotterChanges(true, [.. Views], [])
            : new BlotterChanges(
                false,
                [.. views.Where(entry => !seen.TryGetValue(entry.Key, out var previous) || !ReferenceEquals(previous, entry.Value.View)).Select(entry => entry.Value.View)],
                [.. seen.Keys.Where(requestId => !views.ContainsKey(requestId))]);
}
