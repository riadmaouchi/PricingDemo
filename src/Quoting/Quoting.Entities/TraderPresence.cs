namespace Quoting.Entities;

public sealed record AbsenceWatch(TimeSpan Timeout, TimeSpan Warning)
{
    public const string HaltedBy = "presence watch";
    public const string HaltReason = "reason:noTraderPresent";

    public bool IsOn => Timeout > TimeSpan.Zero;

    public DateTimeOffset? HaltAt(DateTimeOffset lastPresence) => IsOn ? lastPresence + Timeout : null;

    public bool IsDue(DateTimeOffset lastPresence, DateTimeOffset now) => HaltAt(lastPresence) is { } haltAt && now >= haltAt;

    public bool Warns(DateTimeOffset lastPresence, DateTimeOffset now) => HaltAt(lastPresence) is { } haltAt && now >= haltAt - Warning;
}

public sealed class TraderPresence(DateTimeOffset watchedSince)
{
    public static readonly TimeSpan PresentFor = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, DateTimeOffset> lastSeen = new(StringComparer.Ordinal);

    public DateTimeOffset LastPresence { get; private set; } = watchedSince;

    public void Report(string trader, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(trader))
        {
            return;
        }

        lastSeen[trader] = at;
        if (at > LastPresence)
        {
            LastPresence = at;
        }
    }

    public IReadOnlyDictionary<string, DateTimeOffset> LastSeen => lastSeen;

    public IReadOnlyList<string> PresentAt(DateTimeOffset now) =>
        [.. lastSeen.Where(trader => now - trader.Value <= PresentFor).Select(trader => trader.Key).Order(StringComparer.Ordinal)];
}
