using Orleans.Core.Internal;
using Pricing.Contracts;
using Pricing.Entities;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class UnderlyingReactivationTests(PricingClusterFixture fixture)
{
    [Fact]
    public async Task A_watched_chain_is_fed_again_after_its_underlying_lost_its_followers_and_was_reactivated()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(40));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey("ORPHANED", expiry), [new ListedOption(Guid.NewGuid(), OptionRight.Call, 3_000)], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define("ORPHANED", new UnderlyingPricingParameters(0.7, 0.04, 0, Version: 1));
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("ORPHANED");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await using var watch = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For("ORPHANED", expiry))
            .WatchTheoreticalValuesAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);

        await underlying.QuoteVenueSpotAsync("binance", 3_000, TestClock.Current.GetUtcNow());
        await ReadUntilSpotAsync(watch, 3_000);
        await underlying.Cast<IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        var quoting = QuoteContinuouslyAsync(underlying, 3_100, timeout.Token);

        (await ReadUntilSpotAsync(watch, 3_100)).SpotPrice.ShouldBe(3_100);
        await timeout.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(quoting);
    }

    private static async Task<OptionChainTheoreticalValuesUpdate> ReadUntilSpotAsync(IAsyncEnumerator<OptionChainTheoreticalValuesUpdate> watch, double spotPrice)
    {
        while (await watch.MoveNextAsync())
        {
            if (watch.Current.SpotPrice == spotPrice)
            {
                return watch.Current;
            }
        }

        throw new InvalidOperationException("The watch ended before the expected spot.");
    }

    private static async Task QuoteContinuouslyAsync(IUnderlyingGrain underlying, double spotPrice, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await underlying.QuoteVenueSpotAsync("binance", spotPrice, TestClock.Current.GetUtcNow());
            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }
}
