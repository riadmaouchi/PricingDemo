using Pricing.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class UnderlyingTradedVolumeTests(PricingClusterFixture fixture)
{
    [Fact]
    public async Task The_underlying_keeps_each_venue_second_once_from_both_feeders_with_the_larger_volume_and_describes_them_since_an_instant()
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("TRADEDCOIN");
        var second = DateTimeOffset.FromUnixTimeSeconds(TestClock.Current.GetUtcNow().ToUnixTimeSeconds() - 5);
        TradedSecondReading Traded(string venue, DateTimeOffset at, double volume) => new(venue, at, volume, 100, 102, 101, 3);

        await underlying.RecordVenueTradedSecondAsync(Traded("binance", second, 2));
        await underlying.RecordVenueTradedSecondAsync(Traded("binance", second, 1.5));
        await underlying.RecordVenueTradedSecondAsync(Traded("binance", second, 2.5));
        await underlying.RecordVenueTradedSecondAsync(Traded("coinbase", second.AddSeconds(1), 0.5));
        await underlying.RecordVenueTradedSecondAsync(Traded("binance", second.AddMinutes(-30), 9));

        var described = await underlying.DescribeTradedVolumeAsync(second.AddSeconds(-1));
        var later = await underlying.DescribeTradedVolumeAsync(second.AddSeconds(1));

        described.ShouldBe([Traded("binance", second, 2.5), Traded("coinbase", second.AddSeconds(1), 0.5)]);
        later.ShouldBe([Traded("coinbase", second.AddSeconds(1), 0.5)]);
    }
}
