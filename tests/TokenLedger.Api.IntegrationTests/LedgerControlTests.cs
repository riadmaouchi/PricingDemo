using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quoting.Contracts;
using RequestHistory.Contracts;
using TokenLedger.Adapters.Persistence;
using TokenLedger.Adapters.Settlement;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class LedgerControlTests(TokenLedgerApiFactory factory) : IClassFixture<TokenLedgerApiFactory>, IAsyncLifetime
{
    private sealed record AccountRead(decimal Balance, FreezeRead? Freeze);

    private sealed record FreezeRead(string AccountId, string Reason, string FrozenBy, bool YouMayLift);

    private sealed record RequestRead(Guid MovementId, string Account, decimal Amount, string RequestedBy, bool YouMayApprove);

    private sealed record MovementRead(string Kind, string RequestedBy, string? ApprovedBy);

    private sealed record ProblemRead(string Title);

    public ValueTask InitializeAsync()
    {
        factory.ReferencePeg.Status = PegStatus.Held;
        return new(factory.ResetDatabaseAsync());
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Tokens_are_issued_once_a_second_person_sends_the_same_issuance_and_the_decision_log_hears_both()
    {
        var first = FirstPerson();
        await DepositAsync(first, "client-1", 100m);
        var issuance = Guid.NewGuid();

        (await TwoPeople.AskToIssueAsync(first, issuance, "client-1", 60m)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await TwoPeople.AskToIssueAsync(first, issuance, "client-1", 60m)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        (await AccountAsync(first, "client-1")).Balance.ShouldBe(0m);
        (await RequestsAsync(first)).Select(request => (request.MovementId, request.Account, request.Amount, request.RequestedBy, request.YouMayApprove))
            .ShouldBe([(issuance, "client-1", 60m, TestAccessTokens.Subject, false)]);
        (await RequestsAsync(factory.SecondPerson())).ShouldHaveSingleItem().YouMayApprove.ShouldBeTrue();
        await ShouldBeRefusedAsync(await TwoPeople.AskToIssueAsync(factory.SecondPerson(), issuance, "client-1", 61m), "MovementIdAlreadyUsed");

        (await TwoPeople.AskToIssueAsync(factory.SecondPerson(), issuance, "client-1", 60m)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await TwoPeople.AskToIssueAsync(first, issuance, "client-1", 60m)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await AccountAsync(first, "client-1")).Balance.ShouldBe(60m);
        (await RequestsAsync(first)).ShouldBeEmpty();
        var movements = await first.GetFromJsonAsync<MovementRead[]>("/v1/accounts/client-1/movements", TestContext.Current.CancellationToken);
        (movements![0].Kind, movements[0].RequestedBy, movements[0].ApprovedBy).ShouldBe(("Issuance", TestAccessTokens.Subject, TestAccessTokens.SecondPerson));
        (await DecisionsAsync()).Select(decision => (decision.Kind, decision.DecidedBy)).ShouldBe(
            [("TokenIssuanceRequested", TestAccessTokens.Subject), ("TokenIssuanceApproved", TestAccessTokens.SecondPerson)]);
    }

    [Fact]
    public async Task Approvals_sent_at_once_issue_the_tokens_once()
    {
        var first = FirstPerson();
        await DepositAsync(first, "client-1", 100m);
        var issuance = Guid.NewGuid();
        (await TwoPeople.AskToIssueAsync(first, issuance, "client-1", 60m)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        var second = factory.SecondPerson();
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => TwoPeople.AskToIssueAsync(second, issuance, "client-1", 60m)));

        answers.ShouldAllBe(answer => answer.StatusCode == HttpStatusCode.OK);
        (await AccountAsync(first, "client-1")).Balance.ShouldBe(60m);
        (await DecisionsAsync()).Count(decision => decision.Kind == "TokenIssuanceApproved").ShouldBe(1);
    }

    [Fact]
    public async Task A_frozen_account_neither_sends_nor_receives_until_another_person_releases_it()
    {
        var first = FirstPerson();
        await FundAsync(first, "client-1", 100m);
        await FundAsync(first, "desk", 100m);

        (await DecideAsync(first, "account-freezes", "client-1", "suspicious orders")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var freeze = (await AccountAsync(first, "client-1")).Freeze.ShouldNotBeNull();
        (freeze.AccountId, freeze.Reason, freeze.FrozenBy, freeze.YouMayLift).ShouldBe(("client-1", "suspicious orders", TestAccessTokens.Subject, false));
        (await AccountAsync(factory.SecondPerson(), "client-1")).Freeze!.YouMayLift.ShouldBeTrue();
        await ShouldBeRefusedAsync(await TransferAsync(first, "client-1", "desk"), "AccountFrozen");
        await ShouldBeRefusedAsync(await TransferAsync(first, "desk", "client-1"), "AccountFrozen");
        await ShouldBeRefusedAsync(await DecideAsync(factory.SecondPerson(), "account-freezes", "client-1", "again"), "AlreadyFrozen");
        await ShouldBeRefusedAsync(await DecideAsync(first, "account-freeze-lifts", "client-1", "checked"), "SameTrader");

        (await DecideAsync(factory.SecondPerson(), "account-freeze-lifts", "client-1", "orders checked")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await TransferAsync(first, "client-1", "desk")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeRefusedAsync(await DecideAsync(first, "account-freeze-lifts", "client-1", "again"), "NotFrozen");
        (await DecisionsAsync()).Where(decision => decision.Kind.StartsWith("TokenAccount", StringComparison.Ordinal))
            .Select(decision => (decision.Kind, decision.DecidedBy, decision.Reason))
            .ShouldBe([("TokenAccountFrozen", TestAccessTokens.Subject, "suspicious orders"), ("TokenAccountReleased", TestAccessTokens.SecondPerson, "orders checked")]);
    }

    [Fact]
    public async Task An_account_never_used_can_be_frozen_before_its_first_token_arrives()
    {
        var first = FirstPerson();

        (await DecideAsync(first, "account-freezes", "unwanted", "on the refused list")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await first.GetFromJsonAsync<FreezeRead[]>("/v1/account-freezes", TestContext.Current.CancellationToken)).ShouldBe([new FreezeRead("unwanted", "on the refused list", TestAccessTokens.Subject, YouMayLift: false)]);
        await ShouldBeRefusedAsync(await PutAsync(first, $"deposits/{Guid.NewGuid()}", new { account = "unwanted", amount = 1m }), "AccountFrozen");
        (await DecideAsync(first, "account-freezes", "client-1", " ")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(0)]
    public async Task The_trade_of_a_frozen_buyer_waits_and_is_settled_once_the_account_is_released(int price)
    {
        var first = FirstPerson();
        await FundAsync(first, "client-1", 100m);
        await DecideAsync(first, "account-freezes", "client-1", "suspicious orders");
        var trade = new TradeExecuted(
            Guid.CreateVersion7(), Guid.NewGuid(), "client-1", Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 62_000m, "Call", "Buy", 1m, price, 1, TestClock.Current.GetUtcNow());

        (await SettleAsync(trade)).IsSettled.ShouldBeFalse();

        await DecideAsync(factory.SecondPerson(), "account-freeze-lifts", "client-1", "orders checked");
        (await SettleAsync(trade)).IsSettled.ShouldBeTrue();
        (await AccountAsync(first, "client-1")).Balance.ShouldBe(100m - price);
    }

    private HttpClient FirstPerson()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor("token-ledger.read", "token-ledger.move"));
        return client;
    }

    private async Task FundAsync(HttpClient first, string account, decimal amount)
    {
        await DepositAsync(first, account, amount);
        await factory.IssueWithTwoPeopleAsync(first, account, amount);
    }

    private static async Task DepositAsync(HttpClient person, string account, decimal amount) =>
        (await PutAsync(person, $"deposits/{Guid.NewGuid()}", new { account, amount })).StatusCode.ShouldBe(HttpStatusCode.OK);

    private static Task<HttpResponseMessage> TransferAsync(HttpClient person, string fromAccount, string toAccount) =>
        PutAsync(person, $"transfers/{Guid.NewGuid()}", new { fromAccount, toAccount, amount = 1m });

    private static Task<HttpResponseMessage> DecideAsync(HttpClient person, string decision, string account, string reason) =>
        PutAsync(person, $"{decision}/{account}", new { reason });

    private static Task<HttpResponseMessage> PutAsync(HttpClient person, string path, object body) =>
        person.PutAsJsonAsync($"/v1/{path}", body, TestContext.Current.CancellationToken);

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage answer, string refusal)
    {
        answer.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await answer.Content.ReadFromJsonAsync<ProblemRead>(TestContext.Current.CancellationToken))!.Title.ShouldBe(refusal);
    }

    private static async Task<AccountRead> AccountAsync(HttpClient person, string account) =>
        (await person.GetFromJsonAsync<AccountRead>($"/v1/accounts/{account}", TestContext.Current.CancellationToken))!;

    private static async Task<RequestRead[]> RequestsAsync(HttpClient person) =>
        (await person.GetFromJsonAsync<RequestRead[]>("/v1/issuance-requests", TestContext.Current.CancellationToken))!;

    private async Task<SettlementOutcome> SettleAsync(TradeExecuted trade)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SettleTrades>().SettleAsync(TradeExecutedHandler.ToSettlement(trade), TestContext.Current.CancellationToken);
    }

    private async Task<DeskDecisionTaken[]> DecisionsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var told = await scope.ServiceProvider.GetRequiredService<TokenLedgerDbContext>().Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.TopicName == DeskDecisionTopics.DecisionsTaken.Name)
            .OrderBy(message => message.OccurredAt)
            .ToListAsync(TestContext.Current.CancellationToken);
        return [.. told.Select(message => JsonSerializer.Deserialize(message.Payload, DeskDecisionMessagesJsonContext.Default.DeskDecisionTaken)!)];
    }
}
