namespace TokenLedger.Entities;

public sealed record MarginCall(string AccountId, decimal TokensMissing, DateTimeOffset CalledAt, DateTimeOffset? MetAt = null)
{
    public static TimeSpan TimeToAnswer => TimeSpan.FromHours(1);

    public DateTimeOffset DueAt => CalledAt + TimeToAnswer;

    public bool IsOverdueAt(DateTimeOffset now) => MetAt is null && now >= DueAt;
}
