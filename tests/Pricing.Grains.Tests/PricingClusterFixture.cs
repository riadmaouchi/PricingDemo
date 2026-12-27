using Microsoft.Extensions.Configuration;
using Orleans.TestingHost;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

public sealed class PricingClusterFixture : IAsyncLifetime
{
    public TestCluster Cluster { get; } = new TestClusterBuilder(initialSilosCount: 2)
        .AddSiloBuilderConfigurator<PricingSiloConfigurator>()
        .AddClientBuilderConfigurator<TracedClientConfigurator>()
        .Build();

    public async ValueTask InitializeAsync() => await Cluster.DeployAsync();

    public async ValueTask DisposeAsync() => await Cluster.DisposeAsync();

    public async Task FlattenTheDeskAsync()
    {
        var desk = Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        await desk.ReleaseExposureAsync(await desk.DescribeHoldingsAsync());
        (await desk.DescribeHoldingsAsync()).ShouldAllBe(chain => chain.DollarDelta == 0m && chain.VegaPerVolatilityPoint == 0m && (chain.HeldUnits ?? Array.Empty<DeskHeldUnits>()).All(unit => unit.Units == 0m));
    }
}

public sealed class TracedClientConfigurator : IClientBuilderConfigurator
{
    public void Configure(IConfiguration configuration, IClientBuilder clientBuilder) => clientBuilder.AddActivityPropagation();
}

[CollectionDefinition(Name)]
public sealed class PricingClusterCollection : ICollectionFixture<PricingClusterFixture>
{
    public const string Name = "Pricing cluster";
}
