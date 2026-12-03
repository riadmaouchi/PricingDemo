using Pricing.Entities;

namespace Pricing.UseCases;

public readonly record struct ExpiryForward(DateOnly ExpiryDate, double YearsToExpiry, double Carry, double Forward, int Venues, int FuturesPrices);

public static class ForwardCurve
{
    public static IReadOnlyList<ExpiryForward> Of(
        IEnumerable<(DateOnly ExpiryDate, VenueForwardQuote Forward)> venueForwards,
        double? spot,
        DateTimeOffset now,
        TimeSpan staleness) =>
    [
        .. venueForwards
            .Where(entry => now - entry.Forward.QuotedAt <= staleness)
            .GroupBy(entry => entry.ExpiryDate)
            .Select(expiry =>
            {
                var expiresAt = new DateTimeOffset(expiry.Key.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero);
                var years = YearFraction.Actual365Fixed(now, expiresAt);
                return (expiry.Key, years, carry: FuturesCarry.Of(expiry.Select(entry => entry.Forward), years));
            })
            .Where(expiry => expiry.carry is not null)
            .Select(expiry => new ExpiryForward(
                expiry.Key,
                expiry.years,
                expiry.carry!.Value.Carry,
                spot is > 0 ? spot.Value * Math.Exp(expiry.carry.Value.Carry * expiry.years) : double.NaN,
                expiry.carry.Value.Venues,
                expiry.carry.Value.FuturesPrices))
            .OrderBy(point => point.ExpiryDate),
    ];
}
