using MarketData.Entities;

namespace MarketData.Tests;

public sealed class TradedVolumeBookTests
{
    private static readonly DateTimeOffset Second = new(2026, 12, 23, 10, 0, 5, TimeSpan.Zero);

    private static UnderlyingPriceQuote Trade(double price, double? quantity, double millisecondsIntoTheSecond, string venue = "binance", string underlying = "BTC") =>
        new(underlying, price, Second.AddMilliseconds(millisecondsIntoTheSecond), venue, TradedQuantity: quantity);

    [Fact]
    public void The_trades_of_a_second_add_up_to_its_volume_its_range_and_its_volume_weighted_price()
    {
        var book = new TradedVolumeBook();

        book.Record(Trade(100, 1, 0)).ShouldBeTrue();
        book.Record(Trade(103, 2, 400)).ShouldBeTrue();
        book.Record(Trade(99, 1, 999)).ShouldBeTrue();

        book.TakeFinishedSeconds(Second.AddSeconds(3)).ShouldBe([new TradedSecond("BTC", "binance", Second, 4, 99, 103, 101.25, 3)]);
    }

    [Fact]
    public void A_second_is_kept_open_for_its_late_trades_until_its_grace_has_passed()
    {
        var book = new TradedVolumeBook();
        book.Record(Trade(100, 1, 500));

        book.TakeFinishedSeconds(Second.AddSeconds(1) + TradedVolumeBook.LateTradeGrace - TimeSpan.FromTicks(1)).ShouldBeEmpty();
        book.TakeFinishedSeconds(Second.AddSeconds(1) + TradedVolumeBook.LateTradeGrace).ShouldHaveSingleItem().Volume.ShouldBe(1);
    }

    [Fact]
    public void A_trade_arriving_for_a_second_already_published_is_refused_and_never_publishes_it_again()
    {
        var book = new TradedVolumeBook();
        book.Record(Trade(100, 1, 0));
        book.Record(Trade(100, 1, 0, venue: "coinbase"));
        book.TakeFinishedSeconds(Second.AddSeconds(5));

        book.Record(Trade(101, 2, 900)).ShouldBeFalse();
        book.Record(Trade(101, 2, -500)).ShouldBeFalse();
        book.Record(Trade(101, 2, 1_000)).ShouldBeTrue();

        book.TakeFinishedSeconds(Second.AddSeconds(5)).ShouldBe([new TradedSecond("BTC", "binance", Second.AddSeconds(1), 2, 101, 101, 101, 1)]);
    }

    [Theory]
    [InlineData(100, null)]
    [InlineData(100, 0.0)]
    [InlineData(100, -1.0)]
    [InlineData(100, double.NaN)]
    [InlineData(0, 1.0)]
    [InlineData(double.PositiveInfinity, 1.0)]
    public void A_quote_without_a_trade_or_with_an_unreadable_one_adds_nothing(double price, double? quantity)
    {
        var book = new TradedVolumeBook();

        book.Record(Trade(price, quantity, 0)).ShouldBeFalse();

        book.TakeFinishedSeconds(Second.AddMinutes(1)).ShouldBeEmpty();
    }

    [Fact]
    public void Seconds_are_kept_apart_by_venue_and_underlying_and_come_out_oldest_first()
    {
        var book = new TradedVolumeBook();
        book.Record(Trade(10, 1, 1_200, underlying: "ETH"));
        book.Record(Trade(100, 1, 300, venue: "coinbase"));
        book.Record(Trade(100, 1, 100));
        book.Record(Trade(10, 1, 200, underlying: "ETH"));

        book.TakeFinishedSeconds(Second.AddSeconds(10)).Select(second => (second.UnderlyingSymbol, second.Venue, second.StartsAt)).ShouldBe(
        [
            ("BTC", "binance", Second),
            ("BTC", "coinbase", Second),
            ("ETH", "binance", Second),
            ("ETH", "binance", Second.AddSeconds(1)),
        ]);
    }
}
