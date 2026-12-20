using Orleans.Core.Internal;
using Pricing.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class SpotHistoryGrainTests(PricingClusterFixture fixture)
{
    private static async Task<SpotHistoryReading> WaitForHistoryAsync(IUnderlyingGrain underlying)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            if (await underlying.DescribeSpotHistoryAsync() is { Prices.Length: > 0 } history)
            {
                return history;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    [Fact]
    public async Task An_underlying_samples_its_composite_spot_and_keeps_it_across_a_reactivation()
    {
        var now = TestClock.Current.GetUtcNow();
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("HISTORYCOIN");
        (await underlying.DescribeSpotHistoryAsync()).Prices.ShouldBeEmpty();

        await underlying.QuoteVenueSpotAsync("kraken", 60_000, now);
        await underlying.QuoteVenueSpotAsync("coinbase", 60_000, now);

        var history = await WaitForHistoryAsync(underlying);
        history.Prices.ShouldBe([60_000]);
        history.SampledAt.ShouldHaveSingleItem().ShouldBeLessThanOrEqualTo(TestClock.Current.GetUtcNow());
        history.PriceADayBefore.ShouldBeNull();
        history.Spot.ShouldBe(60_000);

        await underlying.Cast<IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);

        var reactivated = await underlying.DescribeSpotHistoryAsync();
        reactivated.Prices.ShouldBe([60_000]);
        reactivated.SampledAt.ShouldBe(history.SampledAt);
    }
}
