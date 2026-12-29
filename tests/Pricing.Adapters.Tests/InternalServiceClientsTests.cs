using Instruments.Contracts.Grpc;
using InternalServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PricingParameters.Contracts.Grpc;
using ServiceDefaults;

namespace Pricing.Adapters.Tests;

public sealed class InternalServiceClientsTests
{
    private static IServiceProvider PricingEngineServicesReaching(string instrumentsAddress, string pricingParametersAddress)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["InternalServices:InstrumentsGrpc"] = instrumentsAddress,
            ["InternalServices:PricingParametersGrpc"] = pricingParametersAddress,
            ["ServiceAuthentication:TokenEndpoint"] = "https://identity.pricing.test/realms/pricing/protocol/openid-connect/token",
            ["ServiceAuthentication:ClientSecret"] = "pricing-engine-secret",
        });
        builder.AddServiceDefaults();
        builder.AddReferenceDataOfThePricing();
        return builder.Build().Services;
    }

    [Fact]
    public void Clients_balance_across_every_replica_resolved_by_kubernetes_dns()
    {
        var services = PricingEngineServicesReaching(
            "dns:///instruments-api-grpc.pricing.svc.cluster.local:8081",
            "dns:///pricing-parameters-api-grpc.pricing.svc.cluster.local:8081");

        Should.NotThrow(() => services.GetRequiredService<OptionChainCatalogService.OptionChainCatalogServiceClient>());
        Should.NotThrow(() => services.GetRequiredService<UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient>());
    }

    [Fact]
    public void The_engine_asks_only_for_the_scopes_of_the_services_it_reaches()
    {
        var history = new Uri("dns:///market-history-recorder-grpc:8081");
        var news = new Uri("dns:///market-news-api-grpc:8081");

        PricingAdaptersHostBuilderExtensions.ScopesReaching(new InternalServiceAddresses()).ShouldBe("instruments.read pricing-parameters.read");
        PricingAdaptersHostBuilderExtensions.ScopesReaching(new InternalServiceAddresses { MarketNewsGrpc = news }).ShouldBe("instruments.read pricing-parameters.read market-news.read");
        PricingAdaptersHostBuilderExtensions.ScopesReaching(new InternalServiceAddresses { MarketHistoryGrpc = history, MarketNewsGrpc = news })
            .ShouldBe("instruments.read pricing-parameters.read market-history.read market-news.read");
        PricingAdaptersHostBuilderExtensions.ScopesReaching(new InternalServiceAddresses { PositionsGrpc = new Uri("dns:///positions-api-grpc:8081") })
            .ShouldBe("instruments.read pricing-parameters.read positions.read");
    }

    [Fact]
    public void Clients_reach_services_found_by_aspire_service_discovery()
    {
        var services = PricingEngineServicesReaching("https://instruments-api", "https://pricing-parameters-api");

        Should.NotThrow(() => services.GetRequiredService<OptionChainCatalogService.OptionChainCatalogServiceClient>());
        Should.NotThrow(() => services.GetRequiredService<UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient>());
    }
}
