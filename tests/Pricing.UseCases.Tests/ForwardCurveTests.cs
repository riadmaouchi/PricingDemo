using Pricing.Entities;

namespace Pricing.UseCases.Tests;

public sealed class ForwardCurveTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly DateOnly March = new(2027, 3, 26);

    private static double YearsTo(DateOnly expiry) =>
        YearFraction.Actual365Fixed(Now, new DateTimeOffset(expiry.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero));

    private static DateTimeOffset VenuesExpireAtEight(DateOnly expiry) => new(expiry.ToDateTime(OptionChain.DefaultExpiryCutoff), TimeSpan.Zero);

    private static (DateOnly, VenueForwardQuote) Quoted(DateOnly expiry, double carry, DateTimeOffset? at = null, bool isFutures = true) =>
        (expiry, new VenueForwardQuote(60_000 * Math.Exp(carry * YearsTo(expiry)), 60_000, isFutures, at ?? Now));

    [Fact]
    public void Each_expiry_gets_the_median_carry_of_its_venues_and_its_forward_on_the_spot_in_expiry_order()
    {
        var curve = ForwardCurve.Of([Quoted(March, 0.06), Quoted(Christmas, 0.04), Quoted(Christmas, 0.08, isFutures: false), Quoted(Christmas, 0.05)], 61_000, Now, TimeSpan.FromMinutes(2), VenuesExpireAtEight);

        curve.Select(point => point.ExpiryDate).ShouldBe([Christmas, March]);
        curve[0].Carry.ShouldBe(0.05, 1e-9);
        (curve[0].Venues, curve[0].FuturesPrices).ShouldBe((3, 2));
        curve[0].Forward.ShouldBe(61_000 * Math.Exp(0.05 * YearsTo(Christmas)), 1e-6);
        curve[1].YearsToExpiry.ShouldBe(YearsTo(March), 1e-12);
    }

    [Fact]
    public void Stale_forwards_are_left_out_and_without_a_spot_the_forward_is_unknown()
    {
        var curve = ForwardCurve.Of([Quoted(March, 0.06, Now.AddMinutes(-3)), Quoted(Christmas, 0.04, Now.AddMinutes(-2))], null, Now, TimeSpan.FromMinutes(2), VenuesExpireAtEight);

        var point = curve.ShouldHaveSingleItem();
        point.ExpiryDate.ShouldBe(Christmas);
        double.IsNaN(point.Forward).ShouldBeTrue();
        ForwardCurve.Of([Quoted(Christmas, 0.04)], 0, Now, TimeSpan.FromMinutes(2), VenuesExpireAtEight)[0].Forward.ShouldBe(double.NaN);
        ForwardCurve.Of([(new DateOnly(2026, 12, 3), new VenueForwardQuote(60_010, 60_000, true, Now))], 60_000, Now, TimeSpan.FromMinutes(2), VenuesExpireAtEight).ShouldBeEmpty();
    }
}
