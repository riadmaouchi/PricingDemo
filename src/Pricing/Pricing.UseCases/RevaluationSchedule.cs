namespace Pricing.UseCases;

public sealed class RevaluationSchedule(TimeSpan timeDecayInterval)
{
    private DateTimeOffset? lastRevaluedAt;

    public bool HasUnrevaluedChange { get; private set; }

    public void MarkChanged() => HasUnrevaluedChange = true;

    public bool IsDueAt(DateTimeOffset now) =>
        HasUnrevaluedChange || lastRevaluedAt is not { } revaluedAt || now - revaluedAt >= timeDecayInterval;

    public void RevaluedAt(DateTimeOffset now)
    {
        HasUnrevaluedChange = false;
        lastRevaluedAt = now;
    }
}
