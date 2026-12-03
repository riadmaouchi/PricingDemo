namespace Pricing.Entities;

public readonly record struct PremiumTickStep(double FromPrice, double TickSize);

public sealed record PremiumTickSchedule(double BaseTickSize, IReadOnlyList<PremiumTickStep> Steps, bool IsQuotedInUnderlying)
{
    public double TickSizeInDollarsAt(double premiumInDollars, double spot)
    {
        if (!(premiumInDollars > 0) || (IsQuotedInUnderlying && !(spot > 0)))
        {
            return double.NaN;
        }

        var quotedPrice = IsQuotedInUnderlying ? premiumInDollars / spot : premiumInDollars;
        var tickSize = BaseTickSize;
        foreach (var step in Steps)
        {
            if (quotedPrice < step.FromPrice)
            {
                break;
            }

            tickSize = step.TickSize;
        }

        return IsQuotedInUnderlying ? tickSize * spot : tickSize;
    }
}
