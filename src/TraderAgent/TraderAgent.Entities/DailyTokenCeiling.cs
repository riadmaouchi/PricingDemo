namespace TraderAgent.Entities;

public readonly record struct DailyTokenCeiling
{
    public DailyTokenCeiling(long tokens)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tokens);
        Tokens = tokens;
    }

    public long Tokens { get; }

    public bool IsReachedBy(long tokensSpent) => tokensSpent >= Tokens;
}
