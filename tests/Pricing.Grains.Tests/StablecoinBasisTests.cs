using Pricing.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class StablecoinBasisTests(PricingClusterFixture fixture)
{
    private static async Task<CompositeSpotReading> WaitForSpotAsync(IUnderlyingGrain underlying, Func<double, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            if (await underlying.DescribeCompositeSpotAsync() is { } spot && isExpected(spot.Price))
            {
                return spot;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    [Fact]
    public async Task An_underlying_converts_its_tether_venues_at_the_basis_its_dollar_venues_quote_for_tether()
    {
        var now = TestClock.Current.GetUtcNow();
        var tether = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("TESTUSDT");
        await tether.QuoteVenueSpotAsync("kraken", 1.002, now);
        await tether.QuoteVenueSpotAsync("coinbase", 1.002, now);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("BASISCOIN");

        await underlying.QuoteVenueSpotAsync("binance", 60_000, now);
        await underlying.QuoteVenueSpotAsync("bybit", 60_000, now);
        await underlying.QuoteVenueSpotAsync("coinbase", 60_120, now);

        (await WaitForSpotAsync(underlying, price => Math.Abs(price - 60_120) < 1e-6)).Price.ShouldBe(60_120, 1e-6);
        (await tether.DescribeCompositeSpotAsync()).ShouldNotBeNull().Price.ShouldBe(1.002, 1e-9);
        var second = DateTimeOffset.FromUnixTimeSeconds(TestClock.Current.GetUtcNow().ToUnixTimeSeconds() - 5);
        await underlying.RecordVenueTradedSecondAsync(new TradedSecondReading("binance", second, 2, 60_000, 61_000, 60_500, 3));
        var traded = (await underlying.DescribeTradedVolumeAsync(second)).ShouldHaveSingleItem();
        traded.Low.ShouldBe(60_120, 1e-6);
        traded.High.ShouldBe(61_122, 1e-6);
        traded.VolumeWeightedPrice.ShouldBe(60_621, 1e-6);
        (traded.Volume, traded.TradeCount).ShouldBe((2, 3));

        var restoredAt = TestClock.Current.GetUtcNow();
        await tether.QuoteVenueSpotAsync("kraken", 1, restoredAt);
        await tether.QuoteVenueSpotAsync("coinbase", 1, restoredAt);
        await underlying.QuoteVenueSpotAsync("binance", 60_000, restoredAt);
        await underlying.QuoteVenueSpotAsync("bybit", 60_000, restoredAt);
        await underlying.QuoteVenueSpotAsync("coinbase", 60_120, restoredAt);
        (await WaitForSpotAsync(underlying, price => Math.Abs(price - 60_000) < 1e-6)).Price.ShouldBe(60_000, 1e-6);
    }
}
