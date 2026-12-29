namespace Pricing.Entities;

public readonly record struct PremiumTickStep(double FromPrice, double TickSize);

public sealed record PremiumTickSchedule(double BaseTickSize, IReadOnlyList<PremiumTickStep> Steps, bool IsQuotedInUnderlying)
{
    public static double ConversionSpotOf(double spot)
    {
        var step = Math.Pow(10, Math.Floor(Math.Log10(spot)) - 1) / 2;
        return Math.Round(spot / step) * step;
    }

    public double TickSizeInDollarsAt(double premiumInDollars, double spot, double conversionSpot)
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

        return IsQuotedInUnderlying ? tickSize * conversionSpot : tickSize;
    }
}
