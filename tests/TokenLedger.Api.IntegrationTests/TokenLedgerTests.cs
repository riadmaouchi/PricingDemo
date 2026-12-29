using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TokenLedger.Adapters.Persistence;

namespace TokenLedger.Api.IntegrationTests;

public sealed class TokenLedgerTests(TokenLedgerApiFactory factory) : IClassFixture<TokenLedgerApiFactory>, IAsyncLifetime
{
    private sealed record AccountRead(string AccountId, decimal Balance, decimal DollarsAwaitingIssuance);

    private sealed record MovementRead(string Kind, string? FromAccount, string? ToAccount, decimal Amount, string RequestedBy, string? Reference);

    private sealed record ReserveRead(bool IsBalanced, decimal ReserveDollars, decimal TokensInCirculation, decimal TokensGap, decimal ReserveGap);

    private sealed record ProblemRead(string Title);

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Tokens_live_from_the_deposit_to_the_redemption_and_the_reserve_follows()
    {
        var teller = CallerWith("token-ledger.read", "token-ledger.move");
        await MoveAsync(teller, "deposits", new { account = "client-1", amount = 1_000m });
        await factory.IssueWithTwoPeopleAsync(teller, "client-1", 800m);
        await MoveAsync(teller, "transfers", new { fromAccount = "client-1", toAccount = "desk", amount = 300.25m, reference = "premium" });
        await MoveAsync(teller, "redemptions", new { account = "desk", amount = 100m });

        (await AccountAsync(teller, "client-1")).ShouldBe(new AccountRead("client-1", 499.75m, 200m));
        (await AccountAsync(teller, "desk")).ShouldBe(new AccountRead("desk", 200.25m, 0m));
        (await ReserveAsync(teller)).ShouldBe(new ReserveRead(true, 900m, 700m, 0m, 0m));
        var movements = await teller.GetFromJsonAsync<MovementRead[]>("/v1/accounts/client-1/movements", TestContext.Current.CancellationToken);
        movements!.Select(movement => (movement.Kind, movement.FromAccount, movement.ToAccount, movement.Amount, movement.Reference, movement.RequestedBy)).ShouldBe(
            [("Transfer", "client-1", "desk", 300.25m, "premium", "integration-trader"), ("Issuance", null, "client-1", 800m, null, "integration-trader"), ("Deposit", null, "client-1", 1_000m, null, "integration-trader")]);
    }

    [Fact]
    public async Task A_movement_sent_many_times_at_once_is_recorded_once()
    {
        var teller = CallerWith("token-ledger.read", "token-ledger.move");
        var movementId = Guid.NewGuid();

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PutAsync(teller, "deposits", movementId, new { account = "client-1", amount = 10m })));

        answers.ShouldAllBe(answer => answer.StatusCode == HttpStatusCode.OK);
        (await AccountAsync(teller, "client-1")).DollarsAwaitingIssuance.ShouldBe(10m);
        await ShouldBeRefusedAsync(await PutAsync(teller, "deposits", movementId, new { account = "client-1", amount = 11m }), "MovementIdAlreadyUsed");
        await ShouldBeRefusedAsync(await PutAsync(teller, "deposits", movementId, new { account = "client-2", amount = 10m }), "MovementIdAlreadyUsed");
    }

    [Fact]
    public async Task Crossed_transfers_asked_at_once_never_spend_a_token_twice_nor_lose_one()
    {
        var teller = CallerWith("token-ledger.read", "token-ledger.move");
        await FundAsync(teller, "a", 10m);
        await FundAsync(teller, "b", 10m);

        var answers = await Task.WhenAll(Enumerable.Range(0, 40).Select(number => PutAsync(
            teller,
            "transfers",
            Guid.NewGuid(),
            number % 4 == 0 ? new { fromAccount = "b", toAccount = "a", amount = 1m } : new { fromAccount = "a", toAccount = "b", amount = 1m })));

        answers.ShouldAllBe(answer => answer.StatusCode == HttpStatusCode.OK || answer.StatusCode == HttpStatusCode.Conflict);
        var (a, b) = ((await AccountAsync(teller, "a")).Balance, (await AccountAsync(teller, "b")).Balance);
        a.ShouldBeGreaterThanOrEqualTo(0m);
        b.ShouldBeGreaterThanOrEqualTo(0m);
        (a + b).ShouldBe(20m);
        (await ReserveAsync(teller)).ShouldBe(new ReserveRead(true, 20m, 20m, 0m, 0m));
    }

    [Fact]
    public async Task Issuances_asked_at_once_never_exceed_the_deposit()
    {
        var teller = CallerWith("token-ledger.read", "token-ledger.move");
        await MoveAsync(teller, "deposits", new { account = "client-1", amount = 5m });

        Guid[] issuances = [.. Enumerable.Range(0, 12).Select(_ => Guid.NewGuid())];
        (await Task.WhenAll(issuances.Select(issuance => TwoPeople.AskToIssueAsync(teller, issuance, "client-1", 1m)))).ShouldAllBe(answer => answer.StatusCode == HttpStatusCode.Accepted);

        var secondPerson = factory.SecondPerson();
        var answers = await Task.WhenAll(issuances.Select(issuance => TwoPeople.AskToIssueAsync(secondPerson, issuance, "client-1", 1m)));

        answers.Count(answer => answer.StatusCode == HttpStatusCode.OK).ShouldBe(5);
        (await AccountAsync(teller, "client-1")).ShouldBe(new AccountRead("client-1", 5m, 0m));
        await ShouldBeRefusedAsync(answers.First(answer => answer.StatusCode != HttpStatusCode.OK), "NotEnoughDollarsDeposited");
    }

    [Fact]
    public async Task A_balance_changed_behind_the_ledger_stops_the_issuance_until_it_is_put_right()
    {
        var teller = CallerWith("token-ledger.read", "token-ledger.move");
        await FundAsync(teller, "client-1", 10m);
        await MoveAsync(teller, "deposits", new { account = "client-1", amount = 5m });
        await ChangeTheBalanceBehindTheLedgerAsync(1m);

        (await ReserveAsync(teller)).ShouldBe(new ReserveRead(false, 15m, 10m, 1m, 0m));
        await ShouldBeRefusedAsync(await PutAsync(teller, "issuances", Guid.NewGuid(), new { account = "client-1", amount = 5m }), "ReserveOutOfBalance");

        await ChangeTheBalanceBehindTheLedgerAsync(-1m);
        await factory.IssueWithTwoPeopleAsync(teller, "client-1", 5m);
        (await ReserveAsync(teller)).IsBalanced.ShouldBeTrue();
    }

    [Fact]
    public async Task A_refused_movement_leaves_no_trace()
    {
        var teller = CallerWith("token-ledger.read", "token-ledger.move");

        await ShouldBeRefusedAsync(await PutAsync(teller, "transfers", Guid.NewGuid(), new { fromAccount = "nobody", toAccount = "desk", amount = 1m }), "NotEnoughTokens");
        await ShouldBeRefusedAsync(await PutAsync(teller, "transfers", Guid.NewGuid(), new { fromAccount = "desk", toAccount = "desk", amount = 1m }), "SameAccount");

        (await teller.GetAsync("/v1/accounts/nobody", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await PutAsync(teller, "deposits", Guid.NewGuid(), new { account = "desk", amount = 0.0000001m })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PutAsync(teller, "deposits", Guid.NewGuid(), new { account = " desk", amount = 1m })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PutAsync(teller, "deposits", Guid.NewGuid(), new { amount = 1m })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Reading_the_ledger_gives_no_right_to_move_tokens()
    {
        (await PutAsync(CallerWith("token-ledger.read"), "deposits", Guid.NewGuid(), new { account = "client-1", amount = 1m })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CallerWith("token-ledger.move").GetAsync("/v1/reserve", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await factory.CreateClient().GetAsync("/v1/reserve", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private HttpClient CallerWith(params string[] scopes)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scopes));
        return client;
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient caller, string kind, Guid movementId, object movement) =>
        caller.PutAsJsonAsync($"/v1/{kind}/{movementId}", movement, TestContext.Current.CancellationToken);

    private static async Task MoveAsync(HttpClient caller, string kind, object movement) =>
        (await PutAsync(caller, kind, Guid.NewGuid(), movement)).StatusCode.ShouldBe(HttpStatusCode.OK);

    private async Task FundAsync(HttpClient caller, string account, decimal amount)
    {
        await MoveAsync(caller, "deposits", new { account, amount });
        await factory.IssueWithTwoPeopleAsync(caller, account, amount);
    }

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage answer, string refusal)
    {
        answer.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await answer.Content.ReadFromJsonAsync<ProblemRead>(TestContext.Current.CancellationToken))!.Title.ShouldBe(refusal);
    }

    private static async Task<AccountRead> AccountAsync(HttpClient caller, string account) =>
        (await caller.GetFromJsonAsync<AccountRead>($"/v1/accounts/{account}", TestContext.Current.CancellationToken))!;

    private static async Task<ReserveRead> ReserveAsync(HttpClient caller) =>
        (await caller.GetFromJsonAsync<ReserveRead>("/v1/reserve", TestContext.Current.CancellationToken))!;

    private async Task ChangeTheBalanceBehindTheLedgerAsync(decimal tokens)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TokenLedgerDbContext>().Accounts
            .ExecuteUpdateAsync(accounts => accounts.SetProperty(account => account.Balance, account => account.Balance + tokens), TestContext.Current.CancellationToken);
    }
}
