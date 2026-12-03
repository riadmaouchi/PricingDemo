using Gateway.Authentication;
using Gateway.OptionChainStreaming;
using Microsoft.Extensions.Configuration;
using Pricing.Contracts;
using Yarp.ReverseProxy.Configuration;

namespace Gateway.Tests;

public sealed class PricingInputsMessageTests
{
    private static readonly PricingInputsReading Reading = new(4, 0.55, 0.04, 0.01, true, false, 60_000, 0.08, 60_200, "ForcedByTheDesk", 0, 0.55, "PutCallParity", 6, 0.05, 0.012, 0.996);

    [Fact]
    public void The_message_carries_every_input_the_engine_used()
    {
        var message = PricingInputsMessage.Of(Reading);

        message.ShouldBe(new PricingInputsMessage(4, 0.55, 0.04, 0.01, true, false, 60_000, 0.08, 60_200, "ForcedByTheDesk", 0, 0.55, "PutCallParity", 6, 0.05, 0.012, 0.996));
    }

    [Fact]
    public void Values_the_engine_could_not_compute_reach_the_desk_as_zero_never_as_not_a_number()
    {
        var message = PricingInputsMessage.Of(Reading with { Forward = double.NaN, AtTheMoneyVolatility = double.PositiveInfinity, RiskFreeRate = double.NaN, DividendYield = double.NaN, DiscountFactor = double.NaN });

        (message.Forward, message.AtTheMoneyVolatility, message.RiskFreeRate, message.DividendYield, message.DiscountFactor).ShouldBe((0.0, 0.0, 0.0, 0.0, 0.0));
    }

    [Fact]
    public void Only_a_trader_can_change_or_calibrate_pricing_parameters_through_the_gateway()
    {
        var routes = GatewayRoutes();

        var changes = routes.Single(route => route.RouteId == "pricing-parameters-changes");
        changes.AuthorizationPolicy.ShouldBe(DeskRoles.TraderPolicy);
        changes.Match.Methods.ShouldNotBeNull().ShouldBe(["PUT", "POST", "PATCH", "DELETE"], ignoreOrder: true);
        changes.Match.Path.ShouldBe(routes.Single(route => route.RouteId == "pricing-parameters").Match.Path);
        changes.Order.ShouldNotBeNull().ShouldBeLessThan(routes.Single(route => route.RouteId == "pricing-parameters").Order ?? 0);
    }

    private static List<RouteConfig> GatewayRoutes()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "Gateway", "Gateway", "appsettings.json")))
        {
            directory = directory.Parent;
        }

        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(directory.ShouldNotBeNull().FullName, "src", "Gateway", "Gateway", "appsettings.json"))
            .Build();
        return
        [
            .. configuration.GetSection("ReverseProxy:Routes").GetChildren().Select(route => new RouteConfig
            {
                RouteId = route.Key,
                Order = route.GetValue<int?>("Order"),
                AuthorizationPolicy = route["AuthorizationPolicy"],
                Match = new RouteMatch { Path = route["Match:Path"], Methods = route.GetSection("Match:Methods").Get<string[]>() },
            }),
        ];
    }
}
