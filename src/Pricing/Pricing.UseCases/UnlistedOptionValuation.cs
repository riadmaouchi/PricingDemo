using Pricing.Entities;

namespace Pricing.UseCases;

public enum UnlistedValuationRefusal
{
    NoSurface,
    NoSpot,
    InvalidTerms,
    BeyondTheListedExpiries,
    SurfaceOutsideTheSpreads,
}

public enum UnlistedCarrySource
{
    Futures,
    Parameters,
}

public readonly record struct UnlistedOptionValue(
    OptionValuation Valuation,
    double Volatility,
    double Forward,
    double Carry,
    UnlistedCarrySource CarrySource,
    double YearsToExpiry);

public readonly record struct UnlistedMarket(
    VolatilitySurface? Surface,
    double ShareWithinTheSpread,
    IReadOnlyList<ExpiryForward> Forwards,
    double Spot,
    double RiskFreeRate,
    double DividendYield);

public static class UnlistedOptionValuation
{
    public const double MinimumShareWithinTheSpread = 0.8;

    public static (UnlistedOptionValue? Value, UnlistedValuationRefusal? Refusal) Of(in UnlistedMarket market, double yearsToExpiry, double strike, OptionRight right)
    {
        if (market.Surface is not { Slices.Count: > 0 } surface)
        {
            return (null, UnlistedValuationRefusal.NoSurface);
        }

        if (RefusalOfTerms(market, yearsToExpiry, strike) is { } refusal)
        {
            return (null, refusal);
        }

        if (yearsToExpiry < surface.Slices[0].YearsToExpiry || yearsToExpiry > surface.Slices[^1].YearsToExpiry)
        {
            return (null, UnlistedValuationRefusal.BeyondTheListedExpiries);
        }

        if (!(market.ShareWithinTheSpread >= MinimumShareWithinTheSpread))
        {
            return (null, UnlistedValuationRefusal.SurfaceOutsideTheSpreads);
        }

        return (ValueOf(market, yearsToExpiry, strike, right, forward => surface.VolatilityAt(strike, forward, yearsToExpiry)), null);
    }

    public static (UnlistedOptionValue? Value, UnlistedValuationRefusal? Refusal) AtVolatility(in UnlistedMarket market, double yearsToExpiry, double strike, OptionRight right, double volatility) =>
        RefusalOfTerms(market, yearsToExpiry, strike) is { } refusal
            ? (null, refusal)
            : (ValueOf(market, yearsToExpiry, strike, right, _ => Math.Max(volatility, DeskVolatilityMarks.LowestDeskVolatility)), null);

    private static UnlistedValuationRefusal? RefusalOfTerms(in UnlistedMarket market, double yearsToExpiry, double strike)
    {
        if (!(market.Spot > 0) || !double.IsFinite(market.Spot))
        {
            return UnlistedValuationRefusal.NoSpot;
        }

        return !(yearsToExpiry > 0) || !(strike > 0) || !double.IsFinite(strike) ? UnlistedValuationRefusal.InvalidTerms : null;
    }

    private static UnlistedOptionValue ValueOf(in UnlistedMarket market, double yearsToExpiry, double strike, OptionRight right, Func<double, double> volatilityAtForward)
    {
        var (carry, carrySource) = CarryAt(market, yearsToExpiry);
        var forward = market.Spot * Math.Exp(carry * yearsToExpiry);
        var volatility = volatilityAtForward(forward);
        var valuation = BlackScholesModel.Value(new UnderlyingMarket(market.Spot, volatility, market.RiskFreeRate, market.RiskFreeRate - carry), right, strike, yearsToExpiry);
        return new UnlistedOptionValue(valuation, volatility, forward, carry, carrySource, yearsToExpiry);
    }

    public static (double Carry, UnlistedCarrySource Source) CarryAt(in UnlistedMarket market, double yearsToExpiry)
    {
        var forwards = market.Forwards.Where(forward => double.IsFinite(forward.Carry) && forward.YearsToExpiry > 0).OrderBy(forward => forward.YearsToExpiry).ToArray();
        if (forwards.Length == 0)
        {
            return (market.RiskFreeRate - market.DividendYield, UnlistedCarrySource.Parameters);
        }

        if (yearsToExpiry <= forwards[0].YearsToExpiry)
        {
            return (forwards[0].Carry, UnlistedCarrySource.Futures);
        }

        for (var index = 1; index < forwards.Length; index++)
        {
            var later = forwards[index];
            if (yearsToExpiry <= later.YearsToExpiry)
            {
                var earlier = forwards[index - 1];
                var share = (yearsToExpiry - earlier.YearsToExpiry) / (later.YearsToExpiry - earlier.YearsToExpiry);
                return (earlier.Carry + ((later.Carry - earlier.Carry) * share), UnlistedCarrySource.Futures);
            }
        }

        return (forwards[^1].Carry, UnlistedCarrySource.Futures);
    }
}
