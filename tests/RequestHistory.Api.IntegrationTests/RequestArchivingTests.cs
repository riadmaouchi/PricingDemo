using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using HttpApiConventions;
using Messaging;
using Microsoft.Extensions.DependencyInjection;
using Quoting.Contracts;
using RequestHistory.Adapters;
using RequestHistory.UseCases;

namespace RequestHistory.Api.IntegrationTests;

public sealed class RequestArchivingTests(RequestHistoryApiFactory factory) : IClassFixture<RequestHistoryApiFactory>, IAsyncLifetime
{
    private static readonly TimeSpan ArchivingTimeout = TimeSpan.FromSeconds(30);
    private static readonly DateTimeOffset SettledAt = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);

    private readonly HashSet<Guid> publishedRequests = [];

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public async ValueTask DisposeAsync()
    {
        if (publishedRequests.Count > 0)
        {
            await RequestsOnceArchivedAsync(
                TraderWithScopes("request-history.read"),
                string.Empty,
                requests => publishedRequests.IsSubsetOf(requests.Select(request => request.RequestId)));
        }
    }

    private sealed record DecisionRead(string Kind);

    private sealed record LegRead(Guid OptionId);

    private sealed record MarkOutRead(long HorizonInMilliseconds, decimal PackageMid, decimal DeskMarkOutPerPackage);

    private sealed record ClientMarkOutRead(string ClientId, long HorizonInMilliseconds, int Trades, decimal DeskMarkOut);

    private sealed record ClientProfitRead(string ClientId, int Trades, int MeasuredTrades, decimal MarginAtTrade, decimal MarketMove, decimal TradedDollarDelta);

    private sealed record RequestRead(Guid RequestId, string ClientId, string Outcome, Guid? TradeId, decimal? TradePrice, LegRead[] Legs, DecisionRead[] Decisions, MarkOutRead[]? MarkOuts = null, decimal? LastBid = null, decimal? LastAsk = null);

    private HttpClient TraderWithScopes(params string[] scopes)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scopes));
        return client;
    }

    private static QuoteRequestSettled Settled(string outcome, string clientId = "client-1", string underlyingSymbol = "BTC", DateTimeOffset? settledAt = null)
    {
        var at = settledAt ?? SettledAt;
        var traded = outcome == "Accepted";
        return new QuoteRequestSettled(
            Guid.CreateVersion7(),
            clientId,
            "Call",
            [new SettledRequestLeg(Guid.NewGuid(), underlyingSymbol, new DateOnly(2026, 12, 25), 62_000m, "Call", 1, "Buy")],
            10m,
            at.AddMinutes(-1),
            at,
            outcome,
            traded ? Guid.CreateVersion7() : null,
            traded ? "Buy" : null,
            traded ? 3_050m : null,
            outcome == "Rejected" ? "too large" : null,
            [
                new SettledRequestDecision(at.AddMinutes(-1), clientId, "Requested", "10"),
                new SettledRequestDecision(at, traded ? clientId : "desk-trader", outcome == "Accepted" ? "Traded" : outcome, string.Empty),
            ],
            traded ? [new SettledMarkOut(1_000, 3_040m, 10m, at.AddSeconds(1)), new SettledMarkOut(60_000, 3_070m, -20m, at.AddSeconds(60))] : [],
            traded ? 3_045m : null,
            traded ? -31_000m : null,
            3_030m,
            3_050m);
    }

    private async Task PublishAsync(QuoteRequestSettled settled, string? messageId = null)
    {
        publishedRequests.Add(settled.RequestId);
        await factory.Services.GetRequiredService<IMessagePublisher>().PublishIdempotentlyAsync(
            QuotingTopics.RequestsSettled, settled.RequestId.ToString(), messageId ?? settled.RequestId.ToString(), settled, TestContext.Current.CancellationToken);
    }

    private static async Task<RequestRead[]> RequestsOnceArchivedAsync(HttpClient trader, string query, Func<RequestRead[], bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(ArchivingTimeout);
        while (true)
        {
            var requests = await trader.GetFromJsonAsync<RequestRead[]>($"/v1/requests{query}", timeout.Token);
            if (isExpected(requests!))
            {
                return requests!;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }
    }

    [Fact]
    public async Task A_settled_request_is_archived_with_its_legs_decisions_and_trade()
    {
        var trader = TraderWithScopes("request-history.read");
        var traded = Settled("Accepted");

        await PublishAsync(traded);

        var archived = (await RequestsOnceArchivedAsync(trader, string.Empty, requests => requests.Length == 1)).ShouldHaveSingleItem();
        archived.RequestId.ShouldBe(traded.RequestId);
        archived.Outcome.ShouldBe("Traded");
        archived.TradeId.ShouldBe(traded.TradeId);
        archived.TradePrice.ShouldBe(3_050m);
        archived.LastBid.ShouldBe(3_030m);
        archived.LastAsk.ShouldBe(3_050m);
        archived.Legs.ShouldHaveSingleItem().OptionId.ShouldBe(traded.Legs[0].OptionId);
        archived.Decisions.Select(decision => decision.Kind).ShouldBe(["Requested", "Traded"], ignoreOrder: false);
    }

    [Fact]
    public async Task A_traded_request_keeps_its_mark_out_and_the_desk_reads_it_summed_per_client_and_horizon()
    {
        var trader = TraderWithScopes("request-history.read");
        await PublishAsync(Settled("Accepted", clientId: "client-7"));
        await PublishAsync(Settled("Accepted", clientId: "client-7"));
        await PublishAsync(Settled("Cancelled", clientId: "client-7"));

        var archived = await RequestsOnceArchivedAsync(trader, "?clientId=client-7", requests => requests.Length == 3);
        var period = $"settledFrom={Uri.EscapeDataString(SettledAt.AddDays(-1).ToString("O"))}&settledBefore={Uri.EscapeDataString(SettledAt.AddDays(1).ToString("O"))}";
        var summary = await trader.GetFromJsonAsync<ClientMarkOutRead[]>($"/v1/requests/mark-outs?{period}", TestContext.Current.CancellationToken);
        var tooLong = await trader.GetAsync(new Uri($"/v1/requests/mark-outs?settledFrom={Uri.EscapeDataString(SettledAt.AddDays(-40).ToString("O"))}&settledBefore={Uri.EscapeDataString(SettledAt.ToString("O"))}", UriKind.Relative), TestContext.Current.CancellationToken);

        archived.Where(request => request.Outcome == "Traded").ShouldAllBe(request => request.MarkOuts!
            .Select(point => new { point.HorizonInMilliseconds, point.PackageMid, point.DeskMarkOutPerPackage })
            .SequenceEqual(new[] { new { HorizonInMilliseconds = 1_000L, PackageMid = 3_040m, DeskMarkOutPerPackage = 10m }, new { HorizonInMilliseconds = 60_000L, PackageMid = 3_070m, DeskMarkOutPerPackage = -20m } }));
        archived.Single(request => request.Outcome == "Cancelled").MarkOuts.ShouldBeEmpty();
        summary!.Where(line => line.ClientId == "client-7").Select(line => (line.ClientId, line.HorizonInMilliseconds, line.Trades, line.DeskMarkOut)).ShouldBe([
            ("client-7", 1_000L, 2, 2 * 10m * 10m),
            ("client-7", 60_000L, 2, 2 * -20m * 10m),
        ]);
        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/v1/requests/")]
    [InlineData("/v1/requests/mark-outs")]
    [InlineData("/v1/requests/client-profits")]
    public async Task A_period_may_be_given_in_the_time_of_the_reader(string path)
    {
        var trader = TraderWithScopes("request-history.read");
        await PublishAsync(Settled("Accepted", clientId: "client-far"));
        await RequestsOnceArchivedAsync(trader, "?clientId=client-far", requests => requests.Length == 1);
        var inNewYork = TimeSpan.FromHours(-5);
        var period = $"settledFrom={Uri.EscapeDataString(SettledAt.AddDays(-1).ToOffset(inNewYork).ToString("O"))}&settledBefore={Uri.EscapeDataString(SettledAt.AddDays(1).ToOffset(inNewYork).ToString("O"))}";

        var answer = await trader.GetAsync(new Uri($"{path}?{period}", UriKind.Relative), TestContext.Current.CancellationToken);

        answer.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("client-far");
    }

    [Fact]
    public async Task The_desk_reads_what_it_earned_with_each_client_over_a_period_of_at_most_a_month()
    {
        var trader = TraderWithScopes("request-history.read");
        await PublishAsync(Settled("Accepted", clientId: "client-9"));
        await PublishAsync(Settled("Accepted", clientId: "client-9") with { DeskDollarDeltaPerPackage = null });
        await PublishAsync(Settled("Cancelled", clientId: "client-9"));
        await RequestsOnceArchivedAsync(trader, "?clientId=client-9", requests => requests.Length == 3);

        string PathFrom(DateTimeOffset from) => $"/v1/requests/client-profits?settledFrom={Uri.EscapeDataString(from.ToString("O"))}&settledBefore={Uri.EscapeDataString(SettledAt.AddDays(1).ToString("O"))}";
        var profits = await trader.GetFromJsonAsync<ClientProfitRead[]>(PathFrom(SettledAt.AddDays(-1)), TestContext.Current.CancellationToken);
        var tooLong = await trader.GetAsync(new Uri(PathFrom(SettledAt.AddDays(-40)), UriKind.Relative), TestContext.Current.CancellationToken);

        profits!.Where(profit => profit.ClientId == "client-9")
            .Select(profit => (profit.Trades, profit.MeasuredTrades, profit.MarginAtTrade, profit.MarketMove, profit.TradedDollarDelta))
            .ShouldBe([(2, 1, 50m, -250m, 310_000m)]);
        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_mark_out_of_an_index_trade_counts_the_hundred_units_of_each_contract()
    {
        var trader = TraderWithScopes("request-history.read");
        await PublishAsync(Settled("Accepted", clientId: "client-index", underlyingSymbol: "SPX"));
        await RequestsOnceArchivedAsync(trader, "?clientId=client-index", requests => requests.Length == 1);

        var period = $"settledFrom={Uri.EscapeDataString(SettledAt.AddDays(-1).ToString("O"))}&settledBefore={Uri.EscapeDataString(SettledAt.AddDays(1).ToString("O"))}";
        var summary = await trader.GetFromJsonAsync<ClientMarkOutRead[]>($"/v1/requests/mark-outs?{period}", TestContext.Current.CancellationToken);

        summary!.Where(line => line.ClientId == "client-index").Select(line => (line.HorizonInMilliseconds, line.DeskMarkOut)).ShouldBe([(1_000L, 10m * 10m * 100m), (60_000L, -20m * 10m * 100m)]);
    }

    [Fact]
    public async Task A_request_delivered_twice_is_archived_once()
    {
        var trader = TraderWithScopes("request-history.read");
        var cancelled = Settled("Cancelled");

        await PublishAsync(cancelled);
        await PublishAsync(cancelled, messageId: Guid.NewGuid().ToString());
        await PublishAsync(Settled("Expired"));

        (await RequestsOnceArchivedAsync(trader, string.Empty, requests => requests.Length == 2))
            .Count(request => request.RequestId == cancelled.RequestId).ShouldBe(1);
    }

    [Fact]
    public async Task Requests_are_browsed_newest_first_by_client_underlying_and_settlement_time()
    {
        var trader = TraderWithScopes("request-history.read");
        await PublishAsync(Settled("Cancelled", clientId: "client-1", settledAt: SettledAt.AddHours(-2)));
        await PublishAsync(Settled("Rejected", clientId: "client-1", settledAt: SettledAt.AddHours(-1)));
        await PublishAsync(Settled("Accepted", clientId: "client-2", underlyingSymbol: "ETH", settledAt: SettledAt));
        await RequestsOnceArchivedAsync(trader, string.Empty, requests => requests.Length == 3);

        var ofClient = await trader.GetFromJsonAsync<RequestRead[]>("/v1/requests?clientId=client-1", TestContext.Current.CancellationToken);
        var ofEther = await trader.GetFromJsonAsync<RequestRead[]>("/v1/requests?underlyingSymbol=eth", TestContext.Current.CancellationToken);
        var lastHour = await trader.GetFromJsonAsync<RequestRead[]>($"/v1/requests?settledFrom={Uri.EscapeDataString(SettledAt.AddMinutes(-90).ToString("O"))}", TestContext.Current.CancellationToken);
        var newest = await trader.GetFromJsonAsync<RequestRead[]>("/v1/requests?limit=1", TestContext.Current.CancellationToken);

        ofClient!.Select(request => request.Outcome).ShouldBe(["Rejected", "Cancelled"], ignoreOrder: false);
        ofEther.ShouldHaveSingleItem().ClientId.ShouldBe("client-2");
        lastHour!.Select(request => request.Outcome).ShouldBe(["Traded", "Rejected"], ignoreOrder: false);
        newest.ShouldHaveSingleItem().Outcome.ShouldBe("Traded");
    }

    [Fact]
    public async Task The_same_request_archived_at_once_by_two_instances_is_kept_once()
    {
        var settled = Settled("Cancelled");

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ArchiveSettledRequest>()
                .ArchiveAsync(QuoteRequestSettledHandler.ToArchivedRequest(settled), TestContext.Current.CancellationToken);
        }));

        outcomes.Order().ShouldBe([ArchivingOutcome.Archived, ArchivingOutcome.AlreadyArchived]);
        (await RequestsOnceArchivedAsync(TraderWithScopes("request-history.read"), string.Empty, requests => requests.Length == 1))
            .ShouldHaveSingleItem().RequestId.ShouldBe(settled.RequestId);
    }

    [Fact]
    public async Task A_client_reads_its_own_settled_requests_without_the_decisions_of_the_desk()
    {
        var alice = $"client-{Guid.NewGuid():N}";
        var traded = Settled("Accepted", alice);
        var rejected = Settled("Rejected", alice, settledAt: SettledAt.AddMinutes(1));
        var someoneElse = Settled("Accepted", $"client-{Guid.NewGuid():N}");
        foreach (var settled in new[] { traded, rejected, someoneElse })
        {
            await PublishAsync(settled);
        }

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueForSubject(alice, "request-history.read-own"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(ArchivingTimeout);
        JsonElement own;
        while (true)
        {
            own = await client.GetFromJsonAsync<JsonElement>("/v1/requests/mine", timeout.Token);
            if (own.GetArrayLength() == 2)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }

        own.EnumerateArray().Select(request => request.GetProperty("requestId").GetGuid()).ShouldBe([rejected.RequestId, traded.RequestId]);
        own[1].GetProperty("tradePrice").GetDecimal().ShouldBe(3_050m);
        own[1].GetProperty("tradedAt").GetDateTimeOffset().ShouldBe(traded.SettledAt);
        own[0].GetProperty("tradedAt").ValueKind.ShouldBe(JsonValueKind.Null);
        own[0].GetProperty("rejectionReason").GetString().ShouldBe("too large");
        own.EnumerateArray().SelectMany(request => request.EnumerateObject().Select(property => property.Name)).ShouldNotContain("decisions");
        own.EnumerateArray().SelectMany(request => request.EnumerateObject().Select(property => property.Name)).ShouldNotContain("clientId");
    }

    [Fact]
    public async Task A_client_reads_the_screen_mid_of_its_trade_only_where_the_gateway_says_the_screen_may_be_shown()
    {
        var bob = $"client-{Guid.NewGuid():N}";
        await PublishAsync(Settled("Accepted", bob) with { ScreenMidAtTrade = 3_040m });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueForSubject(bob, "request-history.read-own"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(ArchivingTimeout);
        JsonElement hidden;
        while (true)
        {
            hidden = await client.GetFromJsonAsync<JsonElement>("/v1/requests/mine", timeout.Token);
            if (hidden.GetArrayLength() == 1)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }

        client.DefaultRequestHeaders.Add(VenueQuotesLicence.HeaderName, VenueQuotesLicence.Shown);
        var shown = await client.GetFromJsonAsync<JsonElement>("/v1/requests/mine", timeout.Token);

        hidden[0].GetProperty("screenMidAtTrade").ValueKind.ShouldBe(JsonValueKind.Null);
        shown[0].GetProperty("screenMidAtTrade").GetDecimal().ShouldBe(3_040m);
    }

    [Fact]
    public async Task Reading_ones_own_requests_needs_its_own_scope_and_the_desk_scope_does_not_give_it()
    {
        using var withTheDeskScope = await TraderWithScopes("request-history.read").GetAsync("/v1/requests/mine", TestContext.Current.CancellationToken);
        using var withTheOwnScope = await TraderWithScopes("request-history.read-own").GetAsync("/v1/requests", TestContext.Current.CancellationToken);

        withTheDeskScope.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        withTheOwnScope.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_history_needs_the_request_history_read_scope()
    {
        using var anonymous = await factory.CreateClient().GetAsync("/v1/requests", TestContext.Current.CancellationToken);
        using var withoutScope = await TraderWithScopes("positions.read").GetAsync("/v1/requests", TestContext.Current.CancellationToken);

        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        withoutScope.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_desk_exports_every_decision_of_a_period_as_csv_oldest_first()
    {
        var trader = TraderWithScopes("request-history.read");
        var rejected = Settled("Rejected", settledAt: SettledAt.AddHours(-1));
        var traded = Settled("Accepted", settledAt: SettledAt);
        await PublishAsync(traded);
        await PublishAsync(rejected);
        await RequestsOnceArchivedAsync(trader, string.Empty, requests => requests.Length == 2);
        var period = $"settledFrom={Uri.EscapeDataString(SettledAt.AddDays(-1).ToString("O"))}&settledBefore={Uri.EscapeDataString(SettledAt.AddDays(1).ToString("O"))}";

        using var exported = await trader.GetAsync($"/v1/requests/decisions?{period}", TestContext.Current.CancellationToken);

        exported.StatusCode.ShouldBe(HttpStatusCode.OK);
        exported.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        var lines = (await exported.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lines[0].ShouldStartWith("request_id,client_id,");
        lines.Length.ShouldBe(7);
        lines[1].ShouldStartWith(rejected.RequestId.ToString());
        lines[3].ShouldEndWith(",Settled,too large");
        lines[6].ShouldStartWith(traded.RequestId.ToString());
    }

    [Fact]
    public async Task The_export_covers_at_most_31_days_and_needs_the_desk_scope()
    {
        var period = $"settledFrom={Uri.EscapeDataString(SettledAt.AddDays(-32).ToString("O"))}&settledBefore={Uri.EscapeDataString(SettledAt.ToString("O"))}";

        using var tooLong = await TraderWithScopes("request-history.read").GetAsync($"/v1/requests/decisions?{period}", TestContext.Current.CancellationToken);
        using var ownScopeOnly = await TraderWithScopes("request-history.read-own").GetAsync($"/v1/requests/decisions?{period}", TestContext.Current.CancellationToken);

        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ownScopeOnly.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}

