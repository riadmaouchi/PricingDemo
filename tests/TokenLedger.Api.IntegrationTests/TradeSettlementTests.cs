using System.Globalization;
using System.Net.Http.Headers;
using Messaging;
using Microsoft.Extensions.DependencyInjection;
using Quoting.Contracts;
using TokenLedger.Adapters.Settlement;
using TokenLedger.UseCases;

namespace TokenLedger.Api.IntegrationTests;

public sealed class TradeSettlementTests(TokenLedgerApiFactory factory) : IClassFixture<TokenLedgerApiFactory>, IAsyncLifetime
{
    private static readonly TimeSpan SettlementTimeout = TimeSpan.FromSeconds(60);

    private sealed record SettlementRead(Guid TradeId, string Buyer, string Seller, decimal Premium, DateTimeOffset? SettledAt);

    private sealed record HoldingRead(Guid OptionId, string UnderlyingSymbol, string Right, decimal Quantity);

    private sealed record AccountRead(decimal Balance);

    private sealed record OpeningRead(string ReferenceToken, string Peg, bool IsOpen);

    private sealed record ReserveRead(bool IsBalanced);

    public ValueTask InitializeAsync()
    {
        factory.ReferencePeg.Status = PegStatus.Held;
        return new(factory.ResetDatabaseAsync());
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_trade_read_from_the_topic_is_paid_and_delivered_together()
    {
        var teller = Teller();
        await FundAsync(teller, "client-1", 5_000m);
        var trade = ClientTrade("Buy", 2m, 1_500m);

        await PublishAsync(trade);
        await PublishAsync(trade);

        (await SettledAsync(teller, trade)).ShouldSatisfyAllConditions(
            settlement => settlement.Buyer.ShouldBe("client-1"),
            settlement => settlement.Seller.ShouldBe("desk"),
            settlement => settlement.Premium.ShouldBe(3_000m));
        (await BalanceAsync(teller, "client-1")).ShouldBe(2_000m);
        (await BalanceAsync(teller, "desk")).ShouldBe(3_000m);
        (await OptionsAsync(teller, "client-1")).Select(TermsOf).ShouldBe([(trade.OptionId, "BTC", "Call", 2m)]);
        (await OptionsAsync(teller, "desk")).Select(TermsOf).ShouldBe([(trade.OptionId, "BTC", "Call", -2m)]);
        (await teller.GetFromJsonAsync<ReserveRead>("/v1/reserve", TestContext.Current.CancellationToken))!.IsBalanced.ShouldBeTrue();
    }

    [Fact]
    public async Task An_option_without_its_payment_is_not_delivered_until_the_buyer_has_the_tokens()
    {
        var teller = Teller();
        await FundAsync(teller, "client-1", 2_999m);
        var trade = ClientTrade("Buy", 2m, 1_500m);

        (await SettleAsync(trade)).IsSettled.ShouldBeFalse();

        (await BalanceAsync(teller, "client-1")).ShouldBe(2_999m);
        (await OptionsAsync(teller, "client-1")).ShouldBeEmpty();
        (await AwaitingAsync(teller)).ShouldHaveSingleItem().TradeId.ShouldBe(trade.TradeId);

        await FundAsync(teller, "client-1", 1m);

        await SettledAsync(teller, trade);
        (await BalanceAsync(teller, "client-1")).ShouldBe(0m);
        (await OptionsAsync(teller, "client-1")).ShouldHaveSingleItem().Quantity.ShouldBe(2m);
        (await AwaitingAsync(teller)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_desk_pays_the_client_who_sells_and_an_index_contract_counts_a_hundred_units()
    {
        var teller = Teller();
        await FundAsync(teller, "desk", 10_000m);
        var trade = ClientTrade("Sell", 1m, 90m) with { UnderlyingSymbol = "SPX" };

        (await SettleAsync(trade)).IsSettled.ShouldBeTrue();

        (await BalanceAsync(teller, "desk")).ShouldBe(1_000m);
        (await BalanceAsync(teller, "client-1")).ShouldBe(9_000m);
        (await OptionsAsync(teller, "client-1")).ShouldHaveSingleItem().Quantity.ShouldBe(-1m);
    }

    [Fact]
    public async Task A_trade_settled_by_several_replicas_at_once_is_paid_and_delivered_once()
    {
        var teller = Teller();
        await FundAsync(teller, "client-1", 10_000m);
        var trade = ClientTrade("Buy", 1m, 1_000m);

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => SettleAsync(trade)));

        outcomes.ShouldAllBe(outcome => outcome.IsSettled);
        (await BalanceAsync(teller, "client-1")).ShouldBe(9_000m);
        (await OptionsAsync(teller, "client-1")).ShouldHaveSingleItem().Quantity.ShouldBe(1m);
    }

    [Fact]
    public async Task Trades_asked_at_once_never_deliver_more_than_the_buyer_can_pay()
    {
        var teller = Teller();
        await FundAsync(teller, "client-1", 3_500m);
        var optionId = Guid.NewGuid();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SettleAsync(ClientTrade("Buy", 1m, 1_000m) with { OptionId = optionId })));

        outcomes.Count(outcome => outcome.IsSettled).ShouldBe(3);
        (await BalanceAsync(teller, "client-1")).ShouldBe(500m);
        (await OptionsAsync(teller, "client-1")).ShouldHaveSingleItem().Quantity.ShouldBe(3m);
        (await AwaitingAsync(teller)).Length.ShouldBe(3);
    }

    [Fact]
    public async Task An_option_worth_less_than_the_smallest_token_is_delivered_without_a_payment()
    {
        var teller = Teller();
        var trade = ClientTrade("Buy", 0.1m, 0.000001m);

        (await SettleAsync(trade)).IsSettled.ShouldBeTrue();

        (await OptionsAsync(teller, "client-1")).ShouldHaveSingleItem().Quantity.ShouldBe(0.1m);
        (await BalanceAsync(teller, "client-1")).ShouldBe(0m);
    }

    [Fact]
    public async Task An_expired_option_is_closed_against_the_payment_of_its_result_and_once_only()
    {
        var teller = Teller();
        await FundAsync(teller, "client-1", 1_000m);
        await FundAsync(teller, "desk", 5_000m);
        var trade = Expired(ClientTrade("Buy", 2m, 500m));
        factory.Positions.DeliveryPrices[("BTC", trade.ExpiryDate.ToString("O", CultureInfo.InvariantCulture))] = 63_500m;
        (await SettleAsync(trade)).IsSettled.ShouldBeTrue();

        (await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SettleExpiriesAsync()))).Sum().ShouldBeLessThanOrEqualTo(1);

        (await BalanceAsync(teller, "client-1")).ShouldBe(3_000m);
        (await BalanceAsync(teller, "desk")).ShouldBe(3_000m);
        (await OptionsAsync(teller, "client-1")).ShouldBeEmpty();
        (await OptionsAsync(teller, "desk")).ShouldBeEmpty();
        (await teller.GetFromJsonAsync<ReserveRead>("/v1/reserve", TestContext.Current.CancellationToken))!.IsBalanced.ShouldBeTrue();
    }

    [Fact]
    public async Task A_client_who_owes_the_result_keeps_the_option_until_the_tokens_are_there()
    {
        var teller = Teller();
        await FundAsync(teller, "desk", 500m);
        var trade = Expired(ClientTrade("Sell", 1m, 500m)) with { UnderlyingSymbol = "ETH" };
        factory.Positions.DeliveryPrices[("ETH", trade.ExpiryDate.ToString("O", CultureInfo.InvariantCulture))] = 63_000m;
        (await SettleAsync(trade)).IsSettled.ShouldBeTrue();

        await SettleExpiriesAsync();

        (await OptionsAsync(teller, "client-1")).ShouldHaveSingleItem().Quantity.ShouldBe(-1m);
        (await BalanceAsync(teller, "client-1")).ShouldBe(500m);

        await FundAsync(teller, "client-1", 500m);
        await SettleExpiriesAsync();

        (await OptionsAsync(teller, "client-1")).ShouldBeEmpty();
        (await BalanceAsync(teller, "client-1")).ShouldBe(0m);
        (await BalanceAsync(teller, "desk")).ShouldBe(1_000m);
    }

    [Fact]
    public async Task An_option_that_ends_worthless_leaves_both_accounts_without_a_payment()
    {
        var teller = Teller();
        await FundAsync(teller, "client-1", 500m);
        var trade = Expired(ClientTrade("Buy", 1m, 500m)) with { UnderlyingSymbol = "SOL" };
        (await SettleAsync(trade)).IsSettled.ShouldBeTrue();

        await SettleExpiriesAsync();
        (await OptionsAsync(teller, "client-1")).ShouldHaveSingleItem();

        factory.Positions.DeliveryPrices[("SOL", trade.ExpiryDate.ToString("O", CultureInfo.InvariantCulture))] = 61_000m;
        await SettleExpiriesAsync();

        (await OptionsAsync(teller, "client-1")).ShouldBeEmpty();
        (await OptionsAsync(teller, "desk")).ShouldBeEmpty();
        (await BalanceAsync(teller, "client-1")).ShouldBe(0m);
        (await BalanceAsync(teller, "desk")).ShouldBe(500m);
    }

    [Fact]
    public async Task A_trade_waits_while_the_reference_stablecoin_has_lost_its_peg()
    {
        var teller = Teller();
        await FundAsync(teller, "client-1", 1_000m);
        var trade = ClientTrade("Buy", 1m, 1_000m);
        factory.ReferencePeg.Status = PegStatus.Lost;

        (await SettleAsync(trade)).ShouldBe(SettlementOutcome.HeldBack);

        (await teller.GetFromJsonAsync<OpeningRead>("/v1/settlement-opening", TestContext.Current.CancellationToken)).ShouldBe(new OpeningRead("USDC", "Lost", false));
        (await AwaitingAsync(teller)).ShouldHaveSingleItem().TradeId.ShouldBe(trade.TradeId);
        (await BalanceAsync(teller, "client-1")).ShouldBe(1_000m);

        factory.ReferencePeg.Status = PegStatus.Held;

        await SettledAsync(teller, trade);
        (await BalanceAsync(teller, "client-1")).ShouldBe(0m);
    }

    private static TradeExecuted Expired(TradeExecuted trade) =>
        trade with { ExpiryDate = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(-2) };

    private async Task<int> SettleExpiriesAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SettleExpiredOptions>().SettleAsync(TestContext.Current.CancellationToken);
    }

    private static (Guid OptionId, string UnderlyingSymbol, string Right, decimal Quantity) TermsOf(HoldingRead holding) =>
        (holding.OptionId, holding.UnderlyingSymbol, holding.Right, holding.Quantity);

    private HttpClient Teller()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestAccessTokens.IssueFor("token-ledger.read", "token-ledger.move"));
        return client;
    }

    private static TradeExecuted ClientTrade(string clientSide, decimal quantity, decimal price) =>
        new(Guid.CreateVersion7(), Guid.NewGuid(), "client-1", Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 62_000m, "Call", clientSide, quantity, price, 1, TestClock.Current.GetUtcNow());

    private async Task PublishAsync(TradeExecuted trade) =>
        await factory.Services.GetRequiredService<IMessagePublisher>().PublishIdempotentlyAsync(
            QuotingTopics.TradesExecuted, trade.RequestId.ToString(), Guid.NewGuid().ToString(), trade, TestContext.Current.CancellationToken);

    private async Task<SettlementOutcome> SettleAsync(TradeExecuted trade)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SettleTrades>().SettleAsync(TradeExecutedHandler.ToSettlement(trade), TestContext.Current.CancellationToken);
    }

    private static async Task FundAsync(HttpClient teller, string account, decimal amount)
    {
        foreach (var kind in (string[])["deposits", "issuances"])
        {
            using var answer = await teller.PutAsJsonAsync($"/v1/{kind}/{Guid.NewGuid()}", new { account, amount }, TestContext.Current.CancellationToken);
            answer.EnsureSuccessStatusCode();
        }
    }

    private static async Task<SettlementRead> SettledAsync(HttpClient teller, TradeExecuted trade)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(SettlementTimeout);
        while (true)
        {
            var settlements = await teller.GetFromJsonAsync<SettlementRead[]>("/v1/settlements?accountId=client-1", timeout.Token);
            if (settlements!.SingleOrDefault(candidate => candidate.TradeId == trade.TradeId) is { SettledAt: not null } settled)
            {
                return settled;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        }
    }

    private static async Task<SettlementRead[]> AwaitingAsync(HttpClient teller) =>
        (await teller.GetFromJsonAsync<SettlementRead[]>("/v1/settlements?awaitingOnly=true", TestContext.Current.CancellationToken))!;

    private static async Task<HoldingRead[]> OptionsAsync(HttpClient teller, string account) =>
        (await teller.GetFromJsonAsync<HoldingRead[]>($"/v1/accounts/{account}/options", TestContext.Current.CancellationToken))!;

    private static async Task<decimal> BalanceAsync(HttpClient teller, string account) =>
        (await teller.GetFromJsonAsync<AccountRead>($"/v1/accounts/{account}", TestContext.Current.CancellationToken))!.Balance;
}
