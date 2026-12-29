using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Quoting.Contracts;
using TokenLedger.Adapters.Settlement;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class OwnAccountTests(TokenLedgerApiFactory factory) : IClassFixture<TokenLedgerApiFactory>, IAsyncLifetime
{
    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_client_reads_its_own_account_and_never_who_recorded_it_nor_the_others()
    {
        factory.ReferencePeg.Status = PegStatus.Held;
        factory.OptionStress.ValueOfEveryOption = 99m;
        var teller = Holding("token-ledger.move");
        foreach (var account in new[] { "desk", "someone-else" })
        {
            await MoveAsync(teller, "deposits", account, 500m);
            await factory.IssueWithTwoPeopleAsync(teller, account, 500m);
        }

        var trade = new TradeExecuted(
            Guid.CreateVersion7(), Guid.NewGuid(), TestAccessTokens.Subject, Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 62_000m, "Call", "Sell", 2m, 150m, 1, TestClock.Current.GetUtcNow());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<SettleTrades>().SettleAsync(TradeExecutedHandler.ToSettlement(trade), TestContext.Current.CancellationToken);
        }

        await MoveAsync(teller, "pledges", TestAccessTokens.Subject, 100m);

        var read = (await Holding("token-ledger.read-own").GetFromJsonAsync<JsonObject>("/v1/accounts/mine", TestContext.Current.CancellationToken))!;

        ((decimal)read["balance"]!, (decimal)read["pledged"]!, (bool)read["settlementsAreOpen"]!).ShouldBe((200m, 100m, true));
        ((decimal)read["margin"]!["required"]!, (decimal)read["margin"]!["tokensMissing"]!).ShouldBe((198m, 100m));
        read["movements"]!.AsArray().Select(movement => ((string)movement!["kind"]!, (bool)movement["isReceived"]!)).ShouldBe([("Pledge", false), ("Transfer", true)]);
        var settlement = read["settlements"]!.AsArray().ShouldHaveSingleItem()!;
        ((bool)settlement["isBought"]!, (decimal)settlement["premium"]!, settlement["settledAt"] is not null).ShouldBe((false, 300m, true));
        read.ToJsonString().ShouldNotContain("someone-else");
        read.ToJsonString().ShouldNotContain("requestedBy");
    }

    [Fact]
    public async Task A_client_without_an_account_reads_an_empty_one()
    {
        var read = (await Holding("token-ledger.read-own").GetFromJsonAsync<JsonObject>("/v1/accounts/mine", TestContext.Current.CancellationToken))!;

        ((decimal)read["balance"]!, read["movements"]!.AsArray().Count, read["margin"]!["callDueAt"]).ShouldBe((0m, 0, null));
    }

    [Theory]
    [InlineData("/v1/accounts/desk")]
    [InlineData("/v1/reserve")]
    [InlineData("/v1/settlements")]
    [InlineData("/v1/margin-calls")]
    public async Task The_right_to_read_its_own_account_opens_nothing_else(string address)
    {
        (await Holding("token-ledger.read-own").GetAsync(address, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Holding("token-ledger.read").GetAsync("/v1/accounts/mine", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private HttpClient Holding(string scope)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor(scope));
        return client;
    }

    private static async Task MoveAsync(HttpClient teller, string kind, string account, decimal amount) =>
        (await teller.PutAsJsonAsync($"/v1/{kind}/{Guid.NewGuid()}", new { account, amount }, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
}
