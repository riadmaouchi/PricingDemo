namespace Pricing.Entities;

public readonly record struct QuotedTotalVariance(double LogMoneyness, double Bid, double Mid, double Ask, double Weight)
{
    public const double PullTowardsMid = 0.01;

    public double OutsideTheSpread(double totalVariance) =>
        totalVariance < Bid ? Bid - totalVariance : totalVariance > Ask ? totalVariance - Ask : 0;

    public double Cost(double totalVariance)
    {
        var outside = OutsideTheSpread(totalVariance);
        var fromMid = totalVariance - Mid;
        return Weight * ((outside * outside) + (PullTowardsMid * fromMid * fromMid));
    }

    public static QuotedTotalVariance[] Of(IReadOnlyList<SmileObservation> observations, IReadOnlyList<OptionImpliedVolatilities>? spreads, double forward, double yearsToExpiry) =>
    [
        .. observations
            .Select((observation, index) => (observation, spread: spreads is { } quoted && index < quoted.Count ? quoted[index] : OptionImpliedVolatilities.Unknown))
            .Where(entry => entry.observation is { Strike: > 0, Volatility: > 0, Weight: > 0 })
            .Select(entry =>
            {
                var mid = entry.observation.Volatility * entry.observation.Volatility * yearsToExpiry;
                var bid = entry.spread.Bid > 0 ? entry.spread.Bid * entry.spread.Bid * yearsToExpiry : mid;
                var ask = entry.spread.Ask > 0 ? entry.spread.Ask * entry.spread.Ask * yearsToExpiry : mid;
                return new QuotedTotalVariance(
                    Math.Log(entry.observation.Strike / forward),
                    Math.Min(bid, mid),
                    mid,
                    Math.Max(ask, mid),
                    SmileCalibration.TotalVarianceWeight(entry.observation, yearsToExpiry));
            }),
    ];
}
