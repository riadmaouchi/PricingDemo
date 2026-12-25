using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using InternalServices;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Pricing.Contracts;
using Quoting.Adapters;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class QuotingRulesComparisonEndpointsTests
{
    private static readonly DateTimeOffset Open = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption Call = new(new Guid(1, 0, 0, new byte[8]), "BTC", new DateOnly(2026, 12, 25), 60_000, QuotedRight.Call);

    private static QuotingRulesComparisonRequest Request => new(" btc ", Open, Open.AddHours(1), [new([new QuotingRuleRequest(1)]), new([new QuotingRuleRequest(1), new QuotingRuleRequest(4, ClientTier: "Gold")])], new Dictionary<string, string> { ["client"] = "Gold" }, 0);

    private static IRecordedRequests Requests(params RecordedRequest[]? requests)
    {
        var recorded = Substitute.For<IRecordedRequests>();
        recorded.SettledBetweenAsync("BTC", Open, Open.AddHours(1), Arg.Any<CancellationToken>()).Returns(requests);
        return recorded;
    }

    private static RecordedRequest Traded(int number, double seconds = 0) =>
        new(new Guid(number, 9, 9, new byte[8]), "client", QuotedStrategy.OfOneOption(Call), 1m, Open.AddSeconds(seconds), new RecordedTrade(ClientSide.Buy, 1_005m));

    private static IRecordedValuations FlatMarket()
    {
        PricedInstant PricedAt(DateTimeOffset at) => new(at, new OptionPricingInputs(1_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 40, 60_000, 60_000, 1, "Smile", null, ValuedAt: at, Delta: 0.5)));
        var valuations = Substitute.For<IRecordedValuations>();
        valuations.OfOptionsAsync(default!, default, default!, default, default)
            .ReturnsForAnyArgs(new Dictionary<Guid, IReadOnlyList<PricedInstant>> { [Call.OptionId] = [.. Enumerable.Range(0, 200).Select(second => PricedAt(Open.AddSeconds(second)))] });
        return valuations;
    }

    private static async Task<HttpResponseMessage> CompareAsync(IRecordedRequests requests, QuotingRulesComparisonRequest request, string scope = "backtests.run")
    {
        await using var factory = new BacktesterFactory();
        await using var backtester = factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(requests).AddSingleton(FlatMarket())));
        using var client = backtester.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scope));
        return await client.PostAsJsonAsync("/v1/quoting-rules-comparisons", request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_trader_compares_rules_on_the_requests_of_a_recorded_period()
    {
        using var response = await CompareAsync(Requests(Traded(1), Traded(2) with { Trade = null }), Request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var comparison = (await response.Content.ReadFromJsonAsync<QuotingRulesComparisonResponse>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        (comparison.UnderlyingSymbol, comparison.RecordedRequests, comparison.WithoutATrade, comparison.WithoutAMarket, comparison.ReplayedRequests).ShouldBe(("BTC", 2, 1, 0, 1));
        comparison.Settings.Select(setting => (setting.Trades, setting.HitRatio, setting.EdgeInDollars)).ShouldBe([(1, 1m, 5m), (0, 0m, 0m)]);
        comparison.Settings[0].MarkOuts.Select(markOut => (markOut.HorizonInMilliseconds, markOut.Dollars)).ShouldBe([(1_000L, 5m), (10_000L, 5m), (60_000L, 5m)]);
        comparison.Settings[0].PeakDollarDelta.ShouldBe(30_000m);
        comparison.Settings[0].RiskRefusals.ShouldBeEmpty();
    }

    public static TheoryData<string, string, string> Refused => new()
    {
        { "underlyingSymbol", "An underlying is required.", """{ "underlyingSymbol": " " }""" },
        { "before", "The period lasts at most a day and ends after it starts.", """{ "before": "2026-12-22T09:00:01Z" }""" },
        { "before", "The period lasts at most a day and ends after it starts.", """{ "before": "2026-12-21T09:00:00Z" }""" },
        { "before", "The period is over.", """{ "from": "2199-12-21T09:00:00Z", "before": "2199-12-21T10:00:00Z" }""" },
        { "clientReactionMilliseconds", "clientReactionMilliseconds is between 0 and 10000.", """{ "clientReactionMilliseconds": 10001 }""" },
        { "clientReactionMilliseconds", "clientReactionMilliseconds is between 0 and 10000.", """{ "clientReactionMilliseconds": -1 }""" },
        { "clientTiers", "Each client has a tier with a name.", """{ "clientTiers": { "client": " " } }""" },
        { "settings", "Between 1 and 4 settings are compared.", """{ "settings": [] }""" },
        { "settings", "Between 1 and 4 settings are compared.", """{ "settings": null }""" },
        { "settings", "Between 1 and 4 settings are compared.", """{ "settings": [{ "rules": [{ "halfSpreadInTicks": 1 }] }, { "rules": [{ "halfSpreadInTicks": 1 }] }, { "rules": [{ "halfSpreadInTicks": 1 }] }, { "rules": [{ "halfSpreadInTicks": 1 }] }, { "rules": [{ "halfSpreadInTicks": 1 }] }] }""" },
        { "settings", "Each setting has at least one rule, within the limits of the automatic pricing rules of the desk.", """{ "settings": [null] }""" },
        { "settings", "Each setting has at least one rule, within the limits of the automatic pricing rules of the desk.", """{ "settings": [{ "rules": [] }] }""" },
        { "settings", "Each setting has at least one rule, within the limits of the automatic pricing rules of the desk.", """{ "settings": [{ "rules": [null] }] }""" },
        { "settings", "Each setting has at least one rule, within the limits of the automatic pricing rules of the desk.", """{ "settings": [{ "rules": [{ "halfSpreadInTicks": 1 }] }, { "rules": [{ "halfSpreadInTicks": -1 }] }] }""" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task A_request_that_cannot_be_replayed_is_refused_by_the_name_of_its_field(string field, string reason, string changes)
    {
        var body = JsonSerializer.SerializeToNode(Request, JsonSerializerOptions.Web)!.AsObject();
        foreach (var (name, value) in System.Text.Json.Nodes.JsonNode.Parse(changes)!.AsObject())
        {
            body[name] = value?.DeepClone();
        }

        using var response = await CompareAsync(Requests(), body.Deserialize<QuotingRulesComparisonRequest>(JsonSerializerOptions.Web)!);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        problem.RootElement.GetProperty("errors").EnumerateObject().Select(error => (error.Name, error.Value[0].GetString())).ShouldBe([(field, reason)]);
    }

    [Fact]
    public async Task The_longest_period_the_slowest_client_and_the_most_settings_are_accepted()
    {
        var requests = Substitute.For<IRecordedRequests>();
        requests.SettledBetweenAsync("BTC", Open, Open.AddDays(1), Arg.Any<CancellationToken>()).Returns([]);
        var setting = Request.Settings![0];

        using var response = await CompareAsync(requests, Request with { Before = Open.AddDays(1), ClientReactionMilliseconds = 10_000, Settings = [setting, setting, setting, setting] });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_rule_of_the_underlying_comes_before_one_for_every_underlying_as_it_does_live()
    {
        QuotingRuleRequest forEveryUnderlying = new(1), forBitcoin = new(4, UnderlyingSymbol: "BTC"), forEther = new(1, UnderlyingSymbol: "ETH");

        using var response = await CompareAsync(Requests(Traded(1)), Request with { Settings = [new([forEveryUnderlying, forBitcoin]), new([forEveryUnderlying, forEther])] });

        var comparison = (await response.Content.ReadFromJsonAsync<QuotingRulesComparisonResponse>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        comparison.Settings.Select(setting => setting.Trades).ShouldBe([0, 1]);
    }

    [Fact]
    public async Task Requests_without_a_market_are_not_counted_as_replayed()
    {
        var beforeTheMarketWasRecorded = Traded(1) with { RequestedAt = Open.AddMinutes(-30) };

        using var response = await CompareAsync(Requests(beforeTheMarketWasRecorded, Traded(2)), Request);

        var comparison = (await response.Content.ReadFromJsonAsync<QuotingRulesComparisonResponse>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        (comparison.RecordedRequests, comparison.WithoutAMarket, comparison.ReplayedRequests).ShouldBe((2, 1, 1));
    }

    [Fact]
    public async Task A_period_with_too_many_requests_to_replay_at_once_says_how_much_market_it_needs()
    {
        using var response = await CompareAsync(Requests([.. Enumerable.Range(0, 60).Select(number => Traded(number, number * 200))]), Request);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("\"before\":[\"The requests of this period need 3 hours of market; at most 2 are replayed at once.\"]");
    }

    [Fact]
    public async Task A_history_that_does_not_answer_is_not_an_empty_comparison()
    {
        using var response = await CompareAsync(Requests(null), Request);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("The recorded requests or their market do not answer");
    }

    [Fact]
    public async Task Another_scope_replays_nothing()
    {
        using var response = await CompareAsync(Requests(), Request, "positions.read");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Requests_are_replayed_only_once_both_histories_are_configured()
    {
        await using var hedgesOnly = new BacktesterFactory(Substitute.For<IRecordedMarket>());
        await using var requestsToo = hedgesOnly.WithWebHostBuilder(host => host.UseSetting("InternalServices:RequestHistoryGrpc", "dns:///request-history-api-grpc:8081").UseSetting("Quoting:QuoteValidity", "00:00:03"));

        hedgesOnly.Services.GetService<IRecordedChainReplay>().ShouldBeNull();
        requestsToo.Services.GetRequiredService<IRecordedChainReplay>().ShouldNotBeNull();
        requestsToo.Services.GetRequiredService<CompareQuotingRules>().ShouldNotBeNull();
        requestsToo.Services.GetRequiredService<LiveQuoting>().QuoteValidity.ShouldBe(TimeSpan.FromSeconds(3));
        RecordedMarketHostBuilderExtensions.ScopesReaching(new InternalServiceAddresses { MarketHistoryGrpc = new Uri("dns:///market") }).ShouldBe("market-history.read");
        RecordedMarketHostBuilderExtensions.ScopesReaching(new InternalServiceAddresses { MarketHistoryGrpc = new Uri("dns:///market"), RequestHistoryGrpc = new Uri("dns:///requests") })
            .ShouldBe("market-history.read request-history.read instruments.read pricing-parameters.read");
    }
}
