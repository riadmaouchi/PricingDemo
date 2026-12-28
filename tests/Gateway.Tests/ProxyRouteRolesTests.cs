using System.Text.Json;
using Gateway.Authentication;

namespace Gateway.Tests;

public sealed class ProxyRouteRolesTests
{
    private static readonly string[] Reads = ["GET", "HEAD"];
    private static readonly string[] DeskOnlyClusters = ["positions-api", "request-history-api", "trader-agent-api", "market-news-api", "token-ledger-api", "quoting-backtester"];

    private sealed record ProxyRoute(string ClusterId, string? AuthorizationPolicy, IReadOnlyList<string> Methods);

    private static IReadOnlyList<ProxyRoute> Routes()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "Gateway", "Gateway", "appsettings.json")))
        {
            directory = directory.Parent;
        }

        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.ShouldNotBeNull().FullName, "src", "Gateway", "Gateway", "appsettings.json")));
        return
        [
            .. settings.RootElement.GetProperty("ReverseProxy").GetProperty("Routes").EnumerateObject().Select(route => new ProxyRoute(
                route.Value.GetProperty("ClusterId").GetString()!,
                route.Value.TryGetProperty("AuthorizationPolicy", out var policy) ? policy.GetString() : null,
                route.Value.GetProperty("Match").TryGetProperty("Methods", out var methods) ? [.. methods.EnumerateArray().Select(method => method.GetString()!)] : [])),
        ];
    }

    [Fact]
    public void Every_route_that_changes_something_is_for_traders_only()
    {
        var changing = Routes().Where(route => route.Methods.Count == 0 || route.Methods.Except(Reads).Any()).ToArray();

        changing.ShouldNotBeEmpty();
        changing.ShouldAllBe(route => route.AuthorizationPolicy == DeskRoles.TraderPolicy);
    }

    [Fact]
    public void The_desk_positions_its_assistant_its_news_its_backtests_and_its_request_history_are_for_traders_only_except_reading_ones_own_requests_and_token_account()
    {
        var deskOnly = Routes().Where(route => DeskOnlyClusters.Contains(route.ClusterId)).ToArray();

        deskOnly.ShouldNotBeEmpty();
        deskOnly.Where(route => route.AuthorizationPolicy != DeskRoles.TraderPolicy)
            .ShouldBe(
                [new ProxyRoute("token-ledger-api", DeskRoles.ClientPolicy, ["GET"]), new ProxyRoute("request-history-api", DeskRoles.ClientPolicy, ["GET"])],
                new ProxyRouteComparer(),
                ignoreOrder: true);
    }

    private sealed class ProxyRouteComparer : IEqualityComparer<ProxyRoute>
    {
        public bool Equals(ProxyRoute? x, ProxyRoute? y) =>
            x is not null && y is not null && x.ClusterId == y.ClusterId && x.AuthorizationPolicy == y.AuthorizationPolicy && x.Methods.SequenceEqual(y.Methods);

        public int GetHashCode(ProxyRoute obj) => HashCode.Combine(obj.ClusterId, obj.AuthorizationPolicy);
    }

    [Fact]
    public void Clients_still_read_the_reference_data_and_the_pricing_parameters()
    {
        var reads = Routes().Where(route => route.AuthorizationPolicy is null).ToArray();

        reads.Select(route => route.ClusterId).ShouldBe(["instruments-api", "pricing-parameters-api"], ignoreOrder: true);
        reads.ShouldAllBe(route => route.Methods.All(method => Reads.Contains(method)) && route.Methods.Count > 0);
    }
}
