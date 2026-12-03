using Microsoft.Extensions.Configuration;
using Orleans.TestingHost;

namespace Pricing.Grains.Tests;

public sealed class PricingClusterFixture : IAsyncLifetime
{
    public TestCluster Cluster { get; } = new TestClusterBuilder(initialSilosCount: 2)
        .AddSiloBuilderConfigurator<PricingSiloConfigurator>()
        .AddClientBuilderConfigurator<TracedClientConfigurator>()
        .Build();

    public async ValueTask InitializeAsync() => await Cluster.DeployAsync();

    public async ValueTask DisposeAsync() => await Cluster.DisposeAsync();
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
