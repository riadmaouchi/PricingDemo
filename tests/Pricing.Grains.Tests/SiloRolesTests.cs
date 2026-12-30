using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Configuration;
using Orleans.TestingHost;
using Pricing.Contracts;
using Pricing.Entities;
using Pricing.Silo;
using Quoting.Contracts;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class SiloRolesTests : IAsyncLifetime
{
    private const int QuotedUnderlyings = 8;

    private readonly TestCluster cluster = new TestClusterBuilder(initialSilosCount: 2)
        .AddSiloBuilderConfigurator<PricingSiloConfigurator>()
        .AddSiloBuilderConfigurator<OneRolePerSilo>()
        .AddClientBuilderConfigurator<ReadsTheGrainsOfTheSilosEverySecond>()
        .Build();

    public async ValueTask InitializeAsync()
    {
        await cluster.DeployAsync();
        await Task.WhenAll(cluster.Silos.Select(silo => cluster.GetSiloServiceProvider(silo.SiloAddress)).Append(cluster.Client.ServiceProvider).Select(KnowsTheGrainsOfEverySiloAsync));
    }

    private async Task KnowsTheGrainsOfEverySiloAsync(IServiceProvider member)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var manifests = member.GetRequiredService<IClusterManifestProvider>();
        if (IsComplete(manifests.Current))
        {
            return;
        }

        await foreach (var manifest in manifests.Updates.WithCancellation(timeout.Token))
        {
            if (IsComplete(manifest))
            {
                return;
            }
        }

        bool IsComplete(Orleans.Metadata.ClusterManifest manifest) => cluster.Silos.All(silo => manifest.Silos.ContainsKey(silo.SiloAddress));
    }

    public async ValueTask DisposeAsync() => await cluster.DisposeAsync();

    [Fact]
    public async Task Requests_are_quoted_from_the_prices_of_the_chains_while_each_role_keeps_its_grains_on_its_own_silos()
    {
        await Task.WhenAll(Enumerable.Range(0, QuotedUnderlyings).Select(index => QuotedAsync($"SILOROLE{index}")));

        var management = cluster.GrainFactory.GetGrain<IManagementGrain>(0);
        var rolesByAssembly = (await management.GetDetailedGrainStatistics(null, null, TestContext.Current.CancellationToken))
            .Select(grain => (Type: $"{grain.GrainType}", grain.SiloAddress))
            .Where(grain => grain.Type.Contains(".Grains.", StringComparison.Ordinal))
            .GroupBy(grain => grain.Type.StartsWith("Quoting.", StringComparison.Ordinal) ? SiloRole.Quoting : SiloRole.Pricing)
            .ToDictionary(grains => grains.Key, grains => grains.Select(grain => grain.SiloAddress).Distinct().ToArray());

        rolesByAssembly[SiloRole.Pricing].ShouldBe([cluster.Primary.ShouldNotBeNull().SiloAddress]);
        rolesByAssembly[SiloRole.Quoting].ShouldBe([cluster.SecondarySilos[0].SiloAddress]);
    }

    private async Task QuotedAsync(string underlyingSymbol)
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var stream = cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await stream.OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, underlyingSymbol, expiry, 60_000m, "Call", 1m));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await foreach (var view in stream.WatchAsync(timeout.Token))
        {
            if (view.Bid > 0 && view.Ask > view.Bid)
            {
                return;
            }
        }

        throw new InvalidOperationException($"{underlyingSymbol} was never quoted.");
    }

    private sealed class OneRolePerSilo : ISiloConfigurator
    {
        public void Configure(ISiloBuilder siloBuilder) =>
            siloBuilder.HostOnlyTheGrainsOf(siloBuilder.Configuration["Orleans:Name"] == Orleans.Runtime.Silo.PrimarySiloName ? SiloRole.Pricing : SiloRole.Quoting, typeof(QuoteStreamGrain).Assembly);
    }

    private sealed class ReadsTheGrainsOfTheSilosEverySecond : IClientBuilderConfigurator
    {
        public void Configure(IConfiguration configuration, IClientBuilder clientBuilder) =>
            clientBuilder.Configure<TypeManagementOptions>(options => options.TypeMapRefreshInterval = TimeSpan.FromSeconds(1));
    }
}
