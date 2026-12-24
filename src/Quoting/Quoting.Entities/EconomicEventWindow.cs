namespace Quoting.Entities;

public sealed record EconomicEventWindow(TimeSpan Before, TimeSpan After)
{
    public const int MaximumWideningInTicks = 50;

    public static readonly TimeSpan Longest = TimeSpan.FromHours(2);
    public static readonly EconomicEventWindow Default = new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10));

    public bool IsValid => Before >= TimeSpan.Zero && Before <= Longest && After >= TimeSpan.Zero && After <= Longest;

    public bool Holds(IEnumerable<DateTimeOffset> scheduledEvents, DateTimeOffset now) =>
        scheduledEvents.Any(scheduledAt => now >= scheduledAt - Before && now < scheduledAt + After);
}
