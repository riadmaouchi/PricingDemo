using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Quoting.Contracts;
using TokenLedger.Adapters.Settlement;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class ClientMarginTests(TokenLedgerApiFactory factory) : IClassFixture<TokenLedgerApiFactory>, IAsyncLifetime
{
    private sealed record AccountRead(decimal Balance, decimal Pledged);

    private sealed record MarginRead(bool IsMeasured, decimal? Required, decimal Pledged, decimal Haircut, decimal CollateralValue, decimal? TokensMissing);

    private sealed record CallRead(string AccountId, decimal TokensMissing, DateTimeOffset CalledAt, DateTimeOffset DueAt, DateTimeOffset? MetAt, bool IsOverdue);

    private sealed record ReserveRead(bool IsBalanced);

    private sealed record ProblemRead(string Title);

    public ValueTask InitializeAsync()
    {
        factory.ReferencePeg.Status = PegStatus.Strained;
        factory.OptionStress.ValueOfEveryOption = 95m;
        return new(factory.ResetDatabaseAsync());
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_client_who_sold_an_option_is_called_pledges_and_keeps_what_the_margin_needs()
    {
        var teller = Teller();
        await FundAsync(teller, "desk", 500m);
        await SellAsync(500m);

        (await MarginAsync(teller)).ShouldBe(new MarginRead(true, 95m, 0m, 0.05m, 0m, 100m));
        (await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CallAsync()))).Sum(round => round.Called).ShouldBeLessThanOrEqualTo(1);
        var call = (await CallsAsync(teller, "openOnly=true")).ShouldHaveSingleItem();
        (call.AccountId, call.TokensMissing, call.DueAt - call.CalledAt, call.IsOverdue).ShouldBe(("client-1", 100m, TimeSpan.FromHours(1), false));

        await MoveAsync(teller, "pledges", 150m);
        await CallAsync();

        (await CallsAsync(teller, "openOnly=true")).ShouldBeEmpty();
        (await CallsAsync(teller, "accountId=client-1")).ShouldHaveSingleItem().MetAt.ShouldNotBeNull();
        await ShouldBeRefusedAsync(await PutAsync(teller, "pledge-releases", 50.01m), "PledgeNeededForTheMargin");
        await MoveAsync(teller, "pledge-releases", 50m);
        (await AccountAsync(teller)).ShouldBe(new AccountRead(400m, 100m));
        (await teller.GetFromJsonAsync<ReserveRead>("/v1/reserve", TestContext.Current.CancellationToken))!.IsBalanced.ShouldBeTrue();
    }

    [Fact]
    public async Task Nothing_is_released_while_the_market_of_an_option_sold_is_unknown()
    {
        var teller = Teller();
        await FundAsync(teller, "desk", 500m);
        await SellAsync(500m);
        await MoveAsync(teller, "pledges", 200m);
        factory.OptionStress.ValueOfEveryOption = null;

        (await MarginAsync(teller)).ShouldBe(new MarginRead(false, null, 200m, 0.05m, 190m, null));
        await ShouldBeRefusedAsync(await PutAsync(teller, "pledge-releases", 1m), "MarginNotMeasured");
        await ShouldBeRefusedAsync(await PutAsync(teller, "pledge-releases", 201m), "NotEnoughTokensPledged");
        (await CallAsync()).ShouldBe(new MarginRound(0, 0, 1));
    }

    [Fact]
    public async Task Releases_asked_at_once_never_go_below_the_margin()
    {
        var teller = Teller();
        await FundAsync(teller, "desk", 500m);
        await SellAsync(500m);
        await MoveAsync(teller, "pledges", 130m);

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PutAsync(teller, "pledge-releases", 10m)));

        answers.Count(answer => answer.StatusCode == HttpStatusCode.OK).ShouldBe(3);
        (await AccountAsync(teller)).ShouldBe(new AccountRead(400m, 100m));
    }

    [Fact]
    public async Task The_pledge_pays_the_result_the_balance_cannot()
    {
        var teller = Teller();
        await FundAsync(teller, "desk", 500m);
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(-2);
        factory.Positions.DeliveryPrices[("XRP", expiry.ToString("O", System.Globalization.CultureInfo.InvariantCulture))] = 62_450m;
        await SellAsync(500m, "XRP", expiry);
        await MoveAsync(teller, "pledges", 400m);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<SettleExpiredOptions>().SettleAsync(TestContext.Current.CancellationToken);
        }

        (await AccountAsync(teller)).ShouldBe(new AccountRead(0m, 50m));
        (await MarginAsync(teller)).Required.ShouldBe(0m);
        (await teller.GetFromJsonAsync<ReserveRead>("/v1/reserve", TestContext.Current.CancellationToken))!.IsBalanced.ShouldBeTrue();
    }

    private HttpClient Teller()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor("token-ledger.read", "token-ledger.move"));
        return client;
    }

    private async Task SellAsync(decimal price, string underlying = "BTC", DateOnly? expiry = null)
    {
        var trade = new TradeExecuted(
            Guid.CreateVersion7(), Guid.NewGuid(), "client-1", Guid.NewGuid(), underlying, expiry ?? new DateOnly(2027, 1, 29), 62_000m, "Call", "Sell", 1m, price, 1, TestClock.Current.GetUtcNow());
        await using var scope = factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<SettleTrades>().SettleAsync(TradeExecutedHandler.ToSettlement(trade), TestContext.Current.CancellationToken)).IsSettled.ShouldBeTrue();
    }

    private async Task<MarginRound> CallAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CallMargins>().CallAsync(TestContext.Current.CancellationToken);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient teller, string kind, decimal amount, string account = "client-1") =>
        teller.PutAsJsonAsync($"/v1/{kind}/{Guid.NewGuid()}", new { account, amount }, TestContext.Current.CancellationToken);

    private static async Task MoveAsync(HttpClient teller, string kind, decimal amount, string account = "client-1") =>
        (await PutAsync(teller, kind, amount, account)).StatusCode.ShouldBe(HttpStatusCode.OK);

    private async Task FundAsync(HttpClient teller, string account, decimal amount)
    {
        await MoveAsync(teller, "deposits", amount, account);
        await factory.IssueWithTwoPeopleAsync(teller, account, amount);
    }

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage answer, string refusal)
    {
        answer.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await answer.Content.ReadFromJsonAsync<ProblemRead>(TestContext.Current.CancellationToken))!.Title.ShouldBe(refusal);
    }

    private static async Task<AccountRead> AccountAsync(HttpClient teller) =>
        (await teller.GetFromJsonAsync<AccountRead>("/v1/accounts/client-1", TestContext.Current.CancellationToken))!;

    private static async Task<MarginRead> MarginAsync(HttpClient teller) =>
        (await teller.GetFromJsonAsync<MarginRead>("/v1/accounts/client-1/margin", TestContext.Current.CancellationToken))!;

    private static async Task<CallRead[]> CallsAsync(HttpClient teller, string filter) =>
        (await teller.GetFromJsonAsync<CallRead[]>($"/v1/margin-calls?{filter}", TestContext.Current.CancellationToken))!;
}
