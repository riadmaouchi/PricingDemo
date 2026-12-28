namespace Quoting.Entities;

public sealed record PastCrisis(string Name, DateOnly FirstDay, DateOnly LastDay);

public sealed record CrisisProfitAndLoss(PastCrisis Crisis, decimal ProfitAndLoss);

public static class PastCrises
{
    public static IReadOnlyList<PastCrisis> All =>
    [
        new("CrashOfMay2021", new DateOnly(2021, 5, 15), new DateOnly(2021, 5, 22)),
        new("LendersOfJune2022", new DateOnly(2022, 6, 10), new DateOnly(2022, 6, 17)),
        new("ExchangeFailureOfNovember2022", new DateOnly(2022, 11, 6), new DateOnly(2022, 11, 9)),
    ];

    public static IReadOnlyList<MarketMove> MovesOf(string underlyingSymbol) => underlyingSymbol switch
    {
        "BTC" =>
        [
            Between((49_410.5, 102.85), (35_931.5, 140.05)),
            Between((29_298.5, 72.55), (19_213.5, 108.67)),
            Between((20_649.5, 56.76), (16_680.5, 114.72)),
        ],
        "ETH" =>
        [
            Between((3_868.5, 128.69), (2_155.6, 186.76)),
            Between((1_664.0, 92.46), (1_001.1, 123.1)),
            Between((1_550.45, 80.67), (1_187.25, 153.93)),
        ],
        _ => [],
    };

    public static IReadOnlyList<CrisisProfitAndLoss> ReplayedOn(IReadOnlyList<IReadOnlyList<decimal>> profitAndLossByUnderlying) =>
        profitAndLossByUnderlying.Count == 0
            ? []
            : [.. All.Select((crisis, index) => new CrisisProfitAndLoss(crisis, profitAndLossByUnderlying.Sum(underlying => underlying[index]))).OrderBy(replayed => replayed.ProfitAndLoss)];

    private static MarketMove Between((double Spot, double VolatilityInPoints) before, (double Spot, double VolatilityInPoints) after) =>
        new(((after.Spot / before.Spot) - 1) * 100, after.VolatilityInPoints - before.VolatilityInPoints);
}
