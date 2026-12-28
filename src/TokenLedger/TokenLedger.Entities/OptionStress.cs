namespace TokenLedger.Entities;

public sealed record MarketMove(double SpotInPercent, double VolatilityInPoints);

public sealed record StressedOption(double Value, IReadOnlyList<double> ValuesAfterEachMove)
{
    public bool IsMeasured =>
        double.IsFinite(Value) && ValuesAfterEachMove.Count == MarginMoves.All.Count && ValuesAfterEachMove.All(double.IsFinite);

    public static StressedOption Fixed(decimal value) =>
        new((double)value, [.. Enumerable.Repeat((double)value, MarginMoves.All.Count)]);
}

public static class MarginMoves
{
    private static double[] SpotMovesInPercent => [-15, -10, -5, 0, 5, 10, 15];

    private static double[] VolatilityMovesInPoints => [-10, 0, 10];

    public static IReadOnlyList<MarketMove> All { get; } =
        [.. SpotMovesInPercent.SelectMany(spot => VolatilityMovesInPoints.Select(volatility => new MarketMove(spot, volatility)))];
}
