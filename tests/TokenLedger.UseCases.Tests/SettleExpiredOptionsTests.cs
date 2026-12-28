using Microsoft.Extensions.Time.Testing;
using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class SettleExpiredOptionsTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly Expiry BitcoinAtChristmas = new("BTC", Christmas);
    private static readonly DateTimeOffset PriceExpected = new(2026, 12, 25, 8, 15, 0, TimeSpan.Zero);

    private readonly ExpiredHoldingsForTests holdings = new();
    private readonly DeliveryPricesForTests deliveryPrices = new();
    private readonly ReferencePegForTests peg = new();
    private readonly FakeTimeProvider time = new(PriceExpected);

    private static OptionHolding Holding(string client, decimal quantity, string underlying = "BTC", decimal strike = 62_000m) =>
        new(client, new DeliveredOption(Guid.NewGuid(), underlying, Christmas, strike, "Call"), quantity);

    private Task<int> SettleAsync() =>
        new SettleExpiredOptions(holdings, deliveryPrices, new OptionTermsForTests(), new ReadSettlementOpening(peg), time).SettleAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Every_client_is_settled_at_the_same_delivery_price_asked_once()
    {
        holdings.Held.AddRange([Holding("client-1", 2m), Holding("client-2", -1m)]);
        deliveryPrices.Published[BitcoinAtChristmas] = 63_000m;

        (await SettleAsync()).ShouldBe(2);

        holdings.Closed.Select(closed => (closed.Result.Client, closed.Result.Payer, closed.Result.Amount, closed.Now))
            .ShouldBe([("client-1", "desk", 2_000m, PriceExpected), ("client-2", "client-2", 1_000m, PriceExpected)]);
        deliveryPrices.Asked.ShouldBe([BitcoinAtChristmas]);
        holdings.ReadUntil.ShouldBe([Christmas]);
    }

    [Fact]
    public async Task The_price_is_not_asked_before_the_venue_can_have_published_it()
    {
        holdings.Held.Add(Holding("client-1", 2m));
        deliveryPrices.Published[BitcoinAtChristmas] = 63_000m;
        var early = new FakeTimeProvider(PriceExpected.AddTicks(-1));

        (await new SettleExpiredOptions(holdings, deliveryPrices, new OptionTermsForTests(), new ReadSettlementOpening(peg), early).SettleAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        deliveryPrices.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_expiry_without_a_price_waits_and_the_others_are_settled()
    {
        holdings.Held.AddRange([Holding("client-1", 1m), Holding("client-1", 1m, "SPX", 5_000m)]);
        deliveryPrices.Published[new Expiry("SPX", Christmas)] = 5_010m;

        (await SettleAsync()).ShouldBe(1);

        holdings.Closed.ShouldHaveSingleItem().Result.Amount.ShouldBe(1_000m);
    }

    [Fact]
    public async Task The_price_kept_the_first_time_is_the_price_for_good()
    {
        holdings.Held.Add(Holding("client-1", 1m));
        holdings.KeptPrices[BitcoinAtChristmas] = 62_500m;
        deliveryPrices.Published[BitcoinAtChristmas] = 63_000m;

        (await SettleAsync()).ShouldBe(1);

        holdings.Closed.ShouldHaveSingleItem().Result.Amount.ShouldBe(500m);
        deliveryPrices.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_result_nobody_can_pay_yet_holds_back_nobody_else()
    {
        holdings.Held.AddRange([Holding("client-1", -1m), Holding("client-2", 1m)]);
        holdings.WithoutTokens.Add("client-1");
        deliveryPrices.Published[BitcoinAtChristmas] = 63_000m;

        (await SettleAsync()).ShouldBe(1);

        holdings.Closed.ShouldHaveSingleItem().Result.Client.ShouldBe("client-2");
    }

    [Fact]
    public async Task No_result_is_paid_while_the_reference_stablecoin_has_lost_its_peg()
    {
        holdings.Held.Add(Holding("client-1", 1m));
        deliveryPrices.Published[BitcoinAtChristmas] = 63_000m;
        peg.Status = PegStatus.Lost;

        (await SettleAsync()).ShouldBe(0);

        holdings.Closed.ShouldBeEmpty();
    }
}
