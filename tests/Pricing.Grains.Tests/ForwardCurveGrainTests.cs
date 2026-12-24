using Pricing.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class ForwardCurveGrainTests(PricingClusterFixture fixture)
{
    [Fact]
    public async Task The_underlying_builds_its_forward_curve_from_the_forwards_its_venues_quote_with_their_chains()
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("FWDCURVE");
        var now = TestClock.Current.GetUtcNow();
        var near = DateOnly.FromDateTime(now.UtcDateTime).AddDays(30);
        var far = near.AddDays(60);
        await underlying.QuoteVenueSpotAsync("deribit", 60_000, now);
        await underlying.QuoteOptionChainMarketAsync(far, new OptionChainMarketQuotes("deribit", now, [], new VenueForwardLine(61_000, 60_000, true, now)));
        await underlying.QuoteOptionChainMarketAsync(near, new OptionChainMarketQuotes("okx", now, [], new VenueForwardLine(60_300, 60_000, true, now)));
        await underlying.QuoteOptionChainMarketAsync(near, new OptionChainMarketQuotes("bybit", now, [], new VenueForwardLine(60_500, 60_000, false, now)));

        var curve = await underlying.DescribeForwardCurveAsync();

        curve.Select(point => point.ExpiryDate).ShouldBe([near, far]);
        (curve[0].Venues, curve[0].FuturesPrices).ShouldBe((2, 1));
        curve[0].Carry.ShouldBe((Math.Log(60_300 / 60_000.0) + Math.Log(60_500 / 60_000.0)) / 2 / curve[0].YearsToExpiry, 1e-9);
        curve[1].Carry.ShouldBe(Math.Log(61_000 / 60_000.0) / curve[1].YearsToExpiry, 1e-9);
        curve[1].Forward.ShouldBeGreaterThan(60_000);
    }

    [Fact]
    public async Task The_time_to_an_expiry_runs_to_the_expiry_time_of_the_product()
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(ExpiryScheduleForTests.UnderlyingExpiringAtTheClose);
        var now = TestClock.Current.GetUtcNow();
        var expiry = DateOnly.FromDateTime(now.UtcDateTime).AddDays(30);
        await underlying.QuoteVenueSpotAsync("simulated", 6_000, now);
        await underlying.QuoteOptionChainMarketAsync(expiry, new OptionChainMarketQuotes("simulated", now, [], new VenueForwardLine(6_020, 6_000, true, now)));

        var point = (await underlying.DescribeForwardCurveAsync()).ShouldHaveSingleItem();

        var expiresAt = new DateTimeOffset(expiry.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) + ExpiryScheduleForTests.Close;
        (point.YearsToExpiry * 365).ShouldBe((expiresAt - now).TotalDays, 0.01);
    }

    [Fact]
    public async Task An_unlisted_option_is_refused_by_name_until_the_underlying_holds_a_surface()
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("UNLISTEDNOSURFACE");
        var now = TestClock.Current.GetUtcNow();
        var expiry = DateOnly.FromDateTime(now.UtcDateTime).AddDays(45);
        await underlying.QuoteVenueSpotAsync("deribit", 60_000, now);

        var reading = await underlying.ValueUnlistedOptionAsync(expiry, 62_000, OptionRightCode.Put);

        reading.ShouldBe(new UnlistedOptionReading(expiry, 62_000, OptionRightCode.Put, "NoSurface"));
        reading.TheoreticalValue.ShouldBeNull();
    }
}
