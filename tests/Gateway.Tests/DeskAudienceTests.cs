using System.Reflection;
using Gateway.Authentication;
using Gateway.DeskModelContext;
using Gateway.DeskPreferences;
using Gateway.OptionChainStreaming;
using Gateway.QuoteRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Tests;

public sealed class DeskAudienceTests
{
    private static IConfiguration ConfigurationWith(string? audience) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [DeskAudience.SettingName] = audience }).Build();

    [Fact]
    public void A_gateway_serves_the_cockpit_unless_it_is_told_to_serve_clients()
    {
        DeskAudience.Of(ConfigurationWith(null)).ShouldBe(GatewayAudience.Cockpit);
        DeskAudience.Of(ConfigurationWith("")).ShouldBe(GatewayAudience.Cockpit);
        DeskAudience.Of(ConfigurationWith("Cockpit")).ShouldBe(GatewayAudience.Cockpit);
        DeskAudience.Of(ConfigurationWith("client")).ShouldBe(GatewayAudience.Client);
        Should.Throw<InvalidOperationException>(() => DeskAudience.Of(ConfigurationWith("staging"))).Message.ShouldContain("staging");
        Should.Throw<InvalidOperationException>(() => DeskAudience.Of(ConfigurationWith("1")));
    }

    [Fact]
    public void The_client_hubs_hold_no_desk_method_at_all()
    {
        PublicMethodsOf(typeof(ClientQuoteRequestHub)).ShouldBe(["Accept", "AcceptPart", "Cancel", "DescribeParentOrders", "RequestStrategy", "RequestStream", "StartParentOrder", "StopOwnParentOrder", "WatchStream"]);
        PublicMethodsOf(typeof(ClientOptionChainHub)).ShouldBe(["DescribeAtTheMoneyTermStructure", "DescribeSpotHistory", "DescribeVenues", "StreamTheoreticalValues"]);
        TraderOnlyMethodsOf(typeof(ClientQuoteRequestHub)).ShouldBeEmpty();
        TraderOnlyMethodsOf(typeof(ClientOptionChainHub)).ShouldBeEmpty();
        TraderOnlyMethodsOf(typeof(QuoteRequestHub)).ShouldContain("HaltQuoting");
        TraderOnlyMethodsOf(typeof(QuoteRequestHub)).ShouldContain("ReportPresence");
        TraderOnlyMethodsOf(typeof(QuoteRequestHub)).ShouldContain("StopParentOrder");
        PublicMethodsOf(typeof(OptionChainHub)).ShouldContain("DescribePricingInputs");
    }

    [Theory]
    [InlineData(GatewayAudience.Client, typeof(ClientOptionChainHub), typeof(ClientQuoteRequestHub), false)]
    [InlineData(GatewayAudience.Cockpit, typeof(OptionChainHub), typeof(QuoteRequestHub), true)]
    public void Each_audience_maps_its_own_hubs_on_the_same_paths_and_only_the_cockpit_serves_the_desk_assistant(
        GatewayAudience audience,
        Type optionChainHub,
        Type quoteRequestHub,
        bool servesTheDeskAssistant)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Authentication:Authority"] = "https://identity.desk-tests.local/realms/pricing" });
        builder.Services.AddSignalR();
        builder.AddDeskModelContext();
        var app = builder.Build();

        app.MapDeskEndpointsFor(audience);

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToList();
        HubOf(endpoints, ClientOptionChainHub.Path).ShouldBe(optionChainHub);
        HubOf(endpoints, ClientQuoteRequestHub.Path).ShouldBe(quoteRequestHub);
        endpoints.Any(endpoint => endpoint.RoutePattern.RawText?.StartsWith(DeskModelContextEndpoint.Path, StringComparison.Ordinal) is true).ShouldBe(servesTheDeskAssistant);
        endpoints.Any(endpoint => endpoint.RoutePattern.RawText == PricingSheetEndpoints.Path).ShouldBe(servesTheDeskAssistant);
        endpoints.Any(endpoint => endpoint.RoutePattern.RawText == DeskLayoutEndpoints.Path).ShouldBe(servesTheDeskAssistant);
        endpoints.Any(endpoint => endpoint.RoutePattern.RawText == HandoverNoteEndpoints.Path).ShouldBe(servesTheDeskAssistant);
    }

    private static Type? HubOf(IEnumerable<RouteEndpoint> endpoints, string path) =>
        endpoints.Where(endpoint => endpoint.RoutePattern.RawText == path).Select(endpoint => endpoint.Metadata.GetMetadata<HubMetadata>()?.HubType).FirstOrDefault(type => type is not null);

    private static string[] PublicMethodsOf(Type hub) =>
    [
        .. hub.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => !method.IsSpecialName && method.DeclaringType is { } declaring && declaring != typeof(Hub) && declaring.IsAssignableTo(typeof(Hub)) && method.GetBaseDefinition().DeclaringType == declaring)
            .Select(method => method.Name)
            .Order(StringComparer.Ordinal),
    ];

    private static string[] TraderOnlyMethodsOf(Type hub) =>
    [
        .. hub.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.GetCustomAttributes<AuthorizeAttribute>().Any(attribute => attribute.Policy == DeskRoles.TraderPolicy))
            .Select(method => method.Name),
    ];
}
