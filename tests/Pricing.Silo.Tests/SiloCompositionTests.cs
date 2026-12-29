using MarketData.Contracts;
using Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Pricing.Grains;
using Quoting.Grains;
using RequestHistory.Contracts;

namespace Pricing.Silo.Tests;

public sealed class SiloCompositionTests
{
    private sealed class SiloWithoutBackgroundWork(SiloRole role = SiloRole.PricingAndQuoting) : WebApplicationFactory<Program>
    {
        public string[] Consumers { get; private set; } = [];

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting($"ConnectionStrings:{OrleansClusterMembership.ConnectionName}", "localhost:6379");
            builder.UseSetting("Orleans:Clustering:ProviderType", "Redis");
            builder.UseSetting("Orleans:Clustering:ServiceKey", OrleansClusterMembership.ConnectionName);
            builder.UseSetting("Orleans:ClusterId", "pricing-cluster");
            builder.UseSetting("Orleans:ServiceId", "pricing-cluster");
            builder.UseSetting("ConnectionStrings:messaging", "nats://localhost:4222");
            builder.UseSetting("ConnectionStrings:flagd", "http://localhost:8013");
            builder.UseSetting(SiloRoleExtensions.ConfigurationKey, role.ToString());
            builder.UseSetting("Quoting:QuoteValidity", "00:00:03");
            builder.ConfigureTestServices(services =>
            {
                Consumers = [.. services.Where(service => service.ServiceType.IsGenericType && service.ServiceType.GetGenericTypeDefinition() == typeof(IMessageHandler<>)).Select(service => service.ServiceType.GetGenericArguments()[0].Name)];
                services.RemoveAll<IHostedService>();
            });
        }
    }

    [Fact]
    public void Every_service_of_the_silo_respects_its_lifetime_when_built_with_development_validation()
    {
        using var silo = new SiloWithoutBackgroundWork();

        silo.Services.GetRequiredService<IMessagePublisher>().ShouldNotBeNull();
        silo.Services.GetRequiredService<IOptions<PricingGrainOptions>>().Value.ShouldNotBeNull();
        silo.Services.GetRequiredService<IOptions<QuotingGrainOptions>>().Value.QuoteValidity.ShouldBe(TimeSpan.FromSeconds(3));
    }

    [Theory]
    [InlineData(SiloRole.PricingAndQuoting, true, true)]
    [InlineData(SiloRole.Pricing, true, false)]
    [InlineData(SiloRole.Quoting, false, true)]
    public void A_silo_offers_the_grains_of_its_role_and_reads_the_market_only_to_price(SiloRole role, bool prices, bool quotes)
    {
        using var silo = new SiloWithoutBackgroundWork(role);

        var grains = silo.Services.GetRequiredService<IOptions<GrainTypeOptions>>().Value.Classes;

        grains.Contains(typeof(OptionChainGrain)).ShouldBe(prices);
        grains.Contains(typeof(UnderlyingGrain)).ShouldBe(prices);
        grains.Contains(typeof(QuoteStreamGrain)).ShouldBe(quotes);
        grains.Contains(typeof(QuoteBlotterGrain)).ShouldBe(quotes);
        silo.Consumers.Contains(nameof(VenueSpotTick)).ShouldBe(prices);
    }

    [Theory]
    [InlineData(SiloRole.Pricing)]
    [InlineData(SiloRole.Quoting)]
    public void Each_role_can_write_the_decisions_its_grains_send_to_the_decision_log(SiloRole role)
    {
        using var silo = new SiloWithoutBackgroundWork(role);

        silo.Services.GetServices<MessageContracts>().ShouldContain(contracts => contracts.JsonMetadata == DeskDecisionMessagesJsonContext.Default);
    }
}
