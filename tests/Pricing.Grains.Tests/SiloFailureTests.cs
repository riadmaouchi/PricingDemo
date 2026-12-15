using Orleans.TestingHost;
using Pricing.Contracts;
using Pricing.Entities;

namespace Pricing.Grains.Tests;

public sealed class SiloFailureTests : IAsyncLifetime
{
    private readonly TestCluster cluster = new TestClusterBuilder(initialSilosCount: 2)
        .AddSiloBuilderConfigurator<PricingSiloConfigurator>()
        .Build();

    public async ValueTask InitializeAsync() => await cluster.DeployAsync();

    public async ValueTask DisposeAsync() => await cluster.DisposeAsync();

    [Fact]
    public async Task Pricing_resumes_on_the_surviving_silo_after_the_other_silo_stops()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(45));
        ListedChainsForTests.Shared.List(new OptionChain(
            new OptionChainKey("FAILOVER", expiry),
            [new ListedOption(Guid.NewGuid(), OptionRight.Call, 3_000)],
            OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define("FAILOVER", new UnderlyingPricingParameters(0.7, 0.04, 0, Version: 1));
        var chainKey = OptionChainGrainKey.For("FAILOVER", expiry);
        await ReceiveUpdateForSpotAsync(chainKey, 3_000);

        await cluster.StopSiloAsync(cluster.SecondarySilos[0], TestContext.Current.CancellationToken);

        var afterFailure = await ReceiveUpdateForSpotAsync(chainKey, 3_100);
        afterFailure.Values.TheoreticalValues.ShouldHaveSingleItem().ShouldBeGreaterThan(0);
    }

    private async Task<OptionChainTheoreticalValuesUpdate> ReceiveUpdateForSpotAsync(string chainKey, double spotPrice)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var quoting = QuoteSpotContinuouslyAsync(spotPrice, timeout.Token);
        try
        {
            while (true)
            {
                try
                {
                    await foreach (var update in cluster.GrainFactory.GetGrain<IOptionChainGrain>(chainKey).WatchTheoreticalValuesAsync(timeout.Token))
                    {
                        if (update.SpotPrice == spotPrice)
                        {
                            return update;
                        }
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
                }
            }
        }
        finally
        {
            await timeout.CancelAsync();
            await quoting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task QuoteSpotContinuouslyAsync(double spotPrice, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await cluster.GrainFactory.GetGrain<IUnderlyingGrain>("FAILOVER").QuoteVenueSpotAsync("binance", spotPrice, TestClock.Current.GetUtcNow());
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }
}
