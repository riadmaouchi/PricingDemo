using Gateway.DeskModelContext;
using Gateway.DeskPreferences;
using Gateway.OptionChainStreaming;
using Gateway.QuoteRequests;

namespace Gateway;

public enum GatewayAudience
{
    Cockpit,
    Client,
}

public static class DeskAudience
{
    public const string SettingName = "Gateway:Audience";

    public static GatewayAudience Of(IConfiguration configuration) =>
        configuration[SettingName] switch
        {
            null or "" => GatewayAudience.Cockpit,
            var named when Enum.TryParse<GatewayAudience>(named, ignoreCase: true, out var audience) && Enum.IsDefined(audience) && !char.IsDigit(named[0]) => audience,
            var unknown => throw new InvalidOperationException($"{SettingName} must be Cockpit or Client, not '{unknown}'."),
        };

    public static bool OffersAssistant(IConfiguration configuration) =>
        Of(configuration) == GatewayAudience.Cockpit && configuration.GetValue<bool>("Gateway:OffersAssistant");

    public static bool OffersSimpleMode(IConfiguration configuration) =>
        Of(configuration) == GatewayAudience.Client && configuration.GetValue($"{ClientSiteOptions.Section}:{nameof(ClientSiteOptions.OffersSimpleMode)}", defaultValue: true);

    public static IEndpointRouteBuilder MapDeskEndpointsFor(this IEndpointRouteBuilder endpoints, GatewayAudience audience)
    {
        if (audience == GatewayAudience.Client)
        {
            endpoints.MapHub<ClientOptionChainHub>(ClientOptionChainHub.Path, hub => hub.CloseOnAuthenticationExpiration = true);
            endpoints.MapHub<ClientQuoteRequestHub>(ClientQuoteRequestHub.Path, hub => hub.CloseOnAuthenticationExpiration = true);
            return endpoints;
        }

        endpoints.MapHub<OptionChainHub>(ClientOptionChainHub.Path, hub => hub.CloseOnAuthenticationExpiration = true);
        endpoints.MapHub<QuoteRequestHub>(ClientQuoteRequestHub.Path, hub => hub.CloseOnAuthenticationExpiration = true);
        endpoints.MapDeskModelContext();
        endpoints.MapPricingSheetEndpoints();
        endpoints.MapDeskLayoutEndpoints();
        endpoints.MapHandoverNoteEndpoints();
        return endpoints;
    }
}
