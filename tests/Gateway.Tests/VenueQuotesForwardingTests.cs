using Gateway.ReverseProxy;
using HttpApiConventions;
using Microsoft.AspNetCore.Http;
using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace Gateway.Tests;

public sealed class VenueQuotesForwardingTests
{
    private static async Task<HttpRequestMessage> ForwardedAsync(bool showsVenueQuotes, string? sentByTheBrowser = null)
    {
        var builder = new TransformBuilderContext();
        VenueQuotesForwarding.TellingWhetherVenueQuotesAreShown(showsVenueQuotes)(builder);
        var proxyRequest = new HttpRequestMessage();
        if (sentByTheBrowser is not null)
        {
            proxyRequest.Headers.Add(VenueQuotesLicence.HeaderName, sentByTheBrowser);
        }

        var context = new RequestTransformContext { HttpContext = new DefaultHttpContext(), ProxyRequest = proxyRequest };
        foreach (var transform in builder.RequestTransforms)
        {
            await transform.ApplyAsync(context);
        }

        return proxyRequest;
    }

    [Fact]
    public async Task The_api_hears_the_screen_may_be_shown_only_from_a_site_licensed_for_it()
    {
        (await ForwardedAsync(showsVenueQuotes: true)).Headers.GetValues(VenueQuotesLicence.HeaderName).ShouldBe([VenueQuotesLicence.Shown]);
        (await ForwardedAsync(showsVenueQuotes: false)).Headers.Contains(VenueQuotesLicence.HeaderName).ShouldBeFalse();
    }

    [Fact]
    public async Task A_browser_cannot_claim_the_screen_for_itself()
    {
        (await ForwardedAsync(showsVenueQuotes: false, sentByTheBrowser: VenueQuotesLicence.Shown)).Headers.Contains(VenueQuotesLicence.HeaderName).ShouldBeFalse();
        (await ForwardedAsync(showsVenueQuotes: true, sentByTheBrowser: "maybe")).Headers.GetValues(VenueQuotesLicence.HeaderName).ShouldBe([VenueQuotesLicence.Shown]);
    }

    [Theory]
    [InlineData(GatewayAudience.Cockpit, false, true)]
    [InlineData(GatewayAudience.Client, true, true)]
    [InlineData(GatewayAudience.Client, false, false)]
    public void The_cockpit_always_shows_the_screen_and_a_client_site_when_licensed(GatewayAudience audience, bool licensed, bool shows)
    {
        VenueQuotesForwarding.ShowsVenueQuotes(audience, new ClientSiteOptions { ShowsVenueQuotes = licensed }).ShouldBe(shows);
    }
}
