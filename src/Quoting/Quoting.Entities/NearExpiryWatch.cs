namespace Quoting.Entities;

public sealed record NearExpiryLoss(string UnderlyingSymbol, DateOnly ExpiryDate, decimal Loss);

public sealed record NearExpiryWatch(TimeSpan Horizon, decimal LossToWarnAt)
{
    public const double SpotMoveInPercent = 5;

    public static readonly NearExpiryWatch Default = new(TimeSpan.FromDays(2), 100_000m);

    public NearExpiryLoss? LargestOf(IEnumerable<StressedChain> chains, ChangesPerUnit changesOf, OptionExpiry expiresAt, DateTimeOffset now) =>
        chains
            .Where(chain => expiresAt(chain.Greeks.UnderlyingSymbol, chain.Greeks.ExpiryDate) - now <= Horizon)
            .Select(chain => new NearExpiryLoss(chain.Greeks.UnderlyingSymbol, chain.Greeks.ExpiryDate, LossOnceHedgedOf(chain, changesOf)))
            .Where(expiry => expiry.Loss > 0m)
            .MaxBy(expiry => expiry.Loss);

    private static decimal LossOnceHedgedOf(StressedChain chain, ChangesPerUnit changesOf)
    {
        var (fall, rise) = (IndexOf(-SpotMoveInPercent), IndexOf(SpotMoveInPercent));
        return -(chain.Units ?? []).Sum(held => changesOf(chain.Greeks.UnderlyingSymbol, held) is { } changes ? held.Units * (decimal)((changes[fall] + changes[rise]) / 2) : 0m);
    }

    private static int IndexOf(double spotMoveInPercent) => StressGrid.Default.Moves.ToList().IndexOf(new MarketMove(spotMoveInPercent, 0));
}
