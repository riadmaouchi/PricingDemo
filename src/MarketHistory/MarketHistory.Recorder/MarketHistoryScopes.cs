using HttpApiConventions;

namespace MarketHistory.Recorder;

public static class MarketHistoryScopes
{
    public static readonly ApiScope Read = new("market-history.read", "Read the recorded market: venue spot ticks and the benchmarks of a period.");

    public static readonly IReadOnlyList<ApiScope> All = [Read];
}
