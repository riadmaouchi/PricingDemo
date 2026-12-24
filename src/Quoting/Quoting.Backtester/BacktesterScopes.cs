using HttpApiConventions;

namespace Quoting.Backtester;

public static class BacktesterScopes
{
    public static readonly ApiScope Run = new("backtests.run", "Replay desk rules on the recorded market; nothing is traded.");

    public static readonly IReadOnlyList<ApiScope> All = [Run];
}
