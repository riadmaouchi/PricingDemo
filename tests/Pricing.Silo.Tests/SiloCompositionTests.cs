using Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Pricing.Grains;
using Quoting.Grains;

namespace Pricing.Silo.Tests;

public sealed class SiloCompositionTests
{
    private sealed class SiloWithoutBackgroundWork : WebApplicationFactory<Program>
    {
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
            builder.UseSetting("Quoting:QuoteValidity", "00:00:03");
            builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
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
}
