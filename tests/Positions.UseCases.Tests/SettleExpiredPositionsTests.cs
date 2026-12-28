using Positions.Entities;

namespace Positions.UseCases.Tests;

public sealed class SettleExpiredPositionsTests
{
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly PositionedOption ChristmasCall = new(Guid.NewGuid(), "BTC", Christmas, 62_000m, OptionRight.Call);
    private static readonly PositionedOption NewYearCall = ChristmasCall with { OptionId = Guid.NewGuid(), ExpiryDate = new DateOnly(2027, 1, 1) };
    private static readonly PositionedOption ChristmasEtherPut = new(Guid.NewGuid(), "ETH", Christmas, 3_000m, OptionRight.Put);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class DeliveryPricesForTests(Dictionary<string, decimal> prices) : IDeliveryPrices
    {
        public List<(string Underlying, DateOnly Expiry)> Asked { get; } = [];

        public Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken)
        {
            Asked.Add((underlyingSymbol, expiryDate));
            return Task.FromResult<decimal?>(prices.TryGetValue(underlyingSymbol, out var price) ? price : null);
        }
    }

    private static async Task<PositionBookForTests> BookWithAsync(params (PositionedOption Option, DeskSide Side)[] trades)
    {
        var book = new PositionBookForTests();
        foreach (var (option, side) in trades)
        {
            await new BookExecutedTrade(book).BookAsync(
                new BookedTrade(Guid.NewGuid(), option, side, 1m, 500m, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), new TradeOrigin(Guid.NewGuid(), "client-1", 1)),
                TestContext.Current.CancellationToken);
        }

        return book;
    }

    private static readonly DateTimeOffset Close = new(2026, 12, 25, 21, 0, 0, TimeSpan.Zero);

    private sealed class ExpiresAtTheClose : IOptionExpirySchedule
    {
        public DateTimeOffset ExpiresAt(string underlyingSymbol, DateOnly expiryDate) => new(expiryDate.ToDateTime(TimeOnly.FromDateTime(Close.UtcDateTime)), TimeSpan.Zero);
    }

    private static SettleExpiredPositions SettlementAt(PositionBookForTests book, DeliveryPricesForTests prices, DateTimeOffset now) =>
        new(book, prices, new ExpiresAtTheClose(), new BookExecutedTrade(book), new FixedTime(now));

    [Fact]
    public async Task Expired_positions_are_settled_once_the_delivery_price_is_published_and_live_ones_are_kept()
    {
        var book = await BookWithAsync((ChristmasCall, DeskSide.Buy), (NewYearCall, DeskSide.Buy));
        var prices = new DeliveryPricesForTests(new() { ["BTC"] = 63_000m });
        var afterPublication = Close + SettleExpiredPositions.DeliveryPricePublicationDelay;

        (await SettlementAt(book, prices, afterPublication).SettleAsync(TestContext.Current.CancellationToken)).ShouldBe(1);

        var settled = (await book.FindAsync(ChristmasCall.OptionId, TestContext.Current.CancellationToken))!;
        (settled.IsFlat, settled.RealizedProfitAndLoss).ShouldBe((true, 500m));
        (await book.FindAsync(NewYearCall.OptionId, TestContext.Current.CancellationToken))!.NetQuantity.ShouldBe(1m);
        prices.Asked.ShouldBe([("BTC", Christmas)]);
    }

    [Fact]
    public async Task Nothing_settles_before_the_delivery_price_is_due_nor_without_it_and_a_second_round_settles_nothing_again()
    {
        var book = await BookWithAsync((ChristmasCall, DeskSide.Sell), (ChristmasEtherPut, DeskSide.Buy));
        var prices = new DeliveryPricesForTests(new() { ["BTC"] = 61_000m });
        var due = Close + SettleExpiredPositions.DeliveryPricePublicationDelay;

        (await SettlementAt(book, prices, due - TimeSpan.FromSeconds(1)).SettleAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        prices.Asked.ShouldBeEmpty();

        (await SettlementAt(book, prices, due).SettleAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
        (await SettlementAt(book, prices, due).SettleAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        (await book.FindAsync(ChristmasCall.OptionId, TestContext.Current.CancellationToken))!.IsFlat.ShouldBeTrue();
        (await book.FindAsync(ChristmasEtherPut.OptionId, TestContext.Current.CancellationToken))!.NetQuantity.ShouldBe(1m);
    }

    [Fact]
    public async Task The_delivery_price_is_read_only_once_the_option_has_expired()
    {
        var prices = new DeliveryPricesForTests(new Dictionary<string, decimal> { ["BTC"] = 63_000m });

        (await ReadAtAsync(prices, Close.AddTicks(-1))).ShouldBeNull();
        prices.Asked.ShouldBeEmpty();
        (await ReadAtAsync(prices, Close)).ShouldBe(63_000m);
        prices.Asked.ShouldBe([("BTC", Christmas)]);
    }

    private static Task<decimal?> ReadAtAsync(DeliveryPricesForTests prices, DateTimeOffset now) =>
        new ReadDeliveryPrice(prices, new ExpiresAtTheClose(), new FixedTime(now)).FindAsync("BTC", Christmas, TestContext.Current.CancellationToken);
}
