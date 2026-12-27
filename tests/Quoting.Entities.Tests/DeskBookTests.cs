namespace Quoting.Entities.Tests;

public sealed class DeskBookTests
{
    private static readonly DateTimeOffset Expiry = new(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly DateOnly January = new(2027, 1, 29);
    private static readonly Guid Call = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Put = new("00000000-0000-0000-0000-000000000002");

    private readonly DeskBook book = new((_, expiryDate) => expiryDate == Christmas ? Expiry : Expiry.AddDays(35));

    [Fact]
    public void Nets_the_trades_of_each_option_of_a_chain()
    {
        book.Book("BTC", Christmas, [new HeldUnits(Put, 2m), new HeldUnits(Call, -3m)]);
        book.Book("BTC", Christmas, [new HeldUnits(Call, 1m)]);
        book.Book("BTC", January, [new HeldUnits(Call, 7m)]);

        book.UnitsHeldOn("BTC", Christmas).ShouldBe([new HeldUnits(Call, -2m), new HeldUnits(Put, 2m)]);
        book.UnitsHeldOn("BTC", January).ShouldBe([new HeldUnits(Call, 7m)]);
        book.OpenChains.ShouldBe([("BTC", Christmas), ("BTC", January)], ignoreOrder: true);
    }

    [Fact]
    public void A_trade_released_or_closed_leaves_nothing_on_its_chain()
    {
        book.Book("BTC", Christmas, [new HeldUnits(Call, -3m)]);

        book.Release("BTC", Christmas, [new HeldUnits(Call, -3m)]);

        book.UnitsHeldOn("BTC", Christmas).ShouldNotBeNull().ShouldBeEmpty();
        book.OpenChains.ShouldBeEmpty();
    }

    [Fact]
    public void A_chain_with_a_trade_of_unknown_units_is_not_known_any_more_whatever_is_traded_next()
    {
        book.Book("BTC", Christmas, [new HeldUnits(Call, 1m)]);
        book.Book("BTC", Christmas, null);
        book.Book("BTC", Christmas, [new HeldUnits(Call, 1m)]);

        book.UnitsHeldOn("BTC", Christmas).ShouldBeNull();
        book.UnitsHeldOn("ETH", Christmas).ShouldBeNull();
    }

    [Fact]
    public void An_expired_chain_is_forgotten_with_what_was_unknown_of_it()
    {
        book.Book("BTC", Christmas, null);
        book.Book("BTC", Christmas, [new HeldUnits(Call, 1m)]);
        book.Book("BTC", January, [new HeldUnits(Call, 7m)]);

        book.ForgetExpiredChains(Expiry.AddSeconds(-1));
        book.OpenChains.Count().ShouldBe(2);
        book.UnitsHeldOn("BTC", Christmas).ShouldBeNull();

        book.ForgetExpiredChains(Expiry);
        book.OpenChains.ShouldBe([("BTC", January)]);
        book.Book("BTC", Christmas, [new HeldUnits(Put, 1m)]);
        book.UnitsHeldOn("BTC", Christmas).ShouldBe([new HeldUnits(Put, 1m)]);
    }

    [Fact]
    public void Only_the_underlying_is_the_underlying()
    {
        new HeldUnits(HeldUnits.Underlying, 1m).IsTheUnderlying.ShouldBeTrue();
        new HeldUnits(Call, 1m).IsTheUnderlying.ShouldBeFalse();
    }

    [Fact]
    public void A_chain_of_unknown_units_is_forgotten_once_expired()
    {
        var expiry = new DateOnly(2027, 1, 29);
        var expiresAt = new DateTimeOffset(2027, 1, 29, 8, 0, 0, TimeSpan.Zero);
        var option = new HeldUnits(Guid.NewGuid(), 1m);
        var expiringBook = new DeskBook((_, _) => expiresAt);
        expiringBook.Book("BTC", expiry, null);
        expiringBook.UnitsHeldOn("BTC", expiry).ShouldBeNull();

        expiringBook.ForgetExpiredChains(expiresAt);
        expiringBook.Book("BTC", expiry, [option]);

        expiringBook.UnitsHeldOn("BTC", expiry).ShouldBe([option]);
    }
}
