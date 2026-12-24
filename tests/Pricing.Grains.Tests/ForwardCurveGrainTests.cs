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

    [Fact]
    public async Task An_unlisted_call_and_an_unlisted_put_are_each_valued_as_what_they_are_on_the_surface()
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("UNLISTEDPRICED");
        var today = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime);
        foreach (var days in new[] { 20, 60, 120 })
        {
            await underlying.ReportChainSmileAsync(today.AddDays(days), FlatSmileAt(days, 60_000));
        }

        var call = await PricedAsync(underlying, today.AddDays(45), OptionRightCode.Call);
        var put = await PricedAsync(underlying, today.AddDays(45), OptionRightCode.Put);

        (call.Right, put.Right).ShouldBe((OptionRightCode.Call, OptionRightCode.Put));
        call.Delta.ShouldNotBeNull().ShouldBeInRange(0.4, 0.7);
        put.Delta.ShouldNotBeNull().ShouldBeInRange(-0.6, -0.3);
    }

    private static ChainSmileReport FlatSmileAt(int days, double forward)
    {
        const double volatility = 0.5;
        var years = days / 365.0;
        double[] strikes = [.. Enumerable.Range(-6, 13).Select(step => forward * Math.Exp(step * 0.05))];
        double[] EveryStrikeAt(double value) => [.. strikes.Select(_ => value)];
        return new ChainSmileReport(
            TestClock.Current.GetUtcNow(), years, forward, volatility * volatility * years, 0, 0, 0, 0.2, 0,
            strikes, EveryStrikeAt(volatility), EveryStrikeAt(1), EveryStrikeAt(volatility - 0.05), EveryStrikeAt(volatility + 0.05));
    }

    private static async Task<UnlistedOptionReading> PricedAsync(IUnderlyingGrain underlying, DateOnly expiry, OptionRightCode right)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var pause = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        while (true)
        {
            await underlying.QuoteVenueSpotAsync("deribit", 60_000, TestClock.Current.GetUtcNow());
            var reading = await underlying.ValueUnlistedOptionAsync(expiry, 60_000, right);
            if (reading.TheoreticalValue is not null)
            {
                return reading;
            }

            await pause.WaitForNextTickAsync(timeout.Token);
        }
    }
}
