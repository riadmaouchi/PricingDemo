using HttpApiConventions;
using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace Gateway.ReverseProxy;

public static class VenueQuotesForwarding
{
    public static bool ShowsVenueQuotes(GatewayAudience audience, ClientSiteOptions clientSite) =>
        audience == GatewayAudience.Cockpit || clientSite.ShowsVenueQuotes;

    public static Action<TransformBuilderContext> TellingWhetherVenueQuotesAreShown(bool showsVenueQuotes) =>
        transformContext => transformContext.AddRequestTransform(requestContext =>
        {
            requestContext.ProxyRequest.Headers.Remove(VenueQuotesLicence.HeaderName);
            if (showsVenueQuotes)
            {
                requestContext.ProxyRequest.Headers.Add(VenueQuotesLicence.HeaderName, VenueQuotesLicence.Shown);
            }

            return ValueTask.CompletedTask;
        });
}
