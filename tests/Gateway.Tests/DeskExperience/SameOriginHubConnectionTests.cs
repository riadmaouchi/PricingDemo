using Gateway.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Tests.DeskExperience;

public sealed class SameOriginHubConnectionTests
{
    [Theory]
    [InlineData("/hubs/option-chains", "https://pricing.localtest.me:8443", 204)]
    [InlineData("/hubs/quote-requests", "https://PRICING.localtest.me:8443", 204)]
    [InlineData("/hubs/option-chains/negotiate", null, 204)]
    [InlineData("/hubs/option-chains", "https://grafana.localtest.me:8443", 403)]
    [InlineData("/hubs/option-chains", "https://pricing.localtest.me:9443", 403)]
    [InlineData("/hubs/option-chains", "https://pricing.localtest.me.attacker.example", 403)]
    [InlineData("/hubs/option-chains", "null", 403)]
    [InlineData("/hubs/option-chains", "file:///pricing.localtest.me:8443", 403)]
    [InlineData("/api/positions/", "https://grafana.localtest.me:8443", 204)]
    public async Task Hub_connections_are_accepted_only_from_the_page_the_gateway_serves(string path, string? origin, int status)
    {
        var application = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());
        application.UseSameOriginHubConnections();
        application.Run(context =>
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Host = new HostString("pricing.localtest.me:8443");
        if (origin is not null)
        {
            context.Request.Headers.Origin = origin;
        }

        await application.Build()(context);

        context.Response.StatusCode.ShouldBe(status);
    }

    [Fact]
    public void Two_origins_in_one_header_are_refused() =>
        SameOriginHubConnections.IsFromTheDeskItself(new(["https://pricing.localtest.me:8443", "https://grafana.localtest.me:8443"]), new HostString("pricing.localtest.me:8443")).ShouldBeFalse();
}
