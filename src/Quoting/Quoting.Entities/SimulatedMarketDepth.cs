namespace Quoting.Entities;

public static class SimulatedMarketDepth
{
    public const int Levels = 8;

    public const decimal HalfSpread = 0.0001m;

    public const decimal LevelSpacing = 0.0002m;

    public const decimal DollarsOnTheFirstLevel = 10_000m;

    public static VenueOrderBook Around(decimal spotPrice, string venue, decimal takerFee) =>
        new(venue, takerFee, SideOf(spotPrice, -1m), SideOf(spotPrice, 1m));

    private static BookLevel[] SideOf(decimal spotPrice, decimal direction) =>
    [
        .. Enumerable.Range(0, Levels).Select(level => new BookLevel(
            decimal.Round(spotPrice * (1m + (direction * (HalfSpread + (level * LevelSpacing)))), 8),
            decimal.Round(DollarsOnTheFirstLevel * (1 << level) / spotPrice, 8))),
    ];
}
