using Microsoft.Extensions.DependencyInjection;
using Positions.Entities;

namespace Positions.UseCases.Tests;

public sealed class BookExecutedTradeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 14, 0, 0, TimeSpan.Zero);
    private static readonly PositionedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, OptionRight.Call);

    private static BookedTrade Trade(DeskSide side, decimal quantity, decimal price, Guid? tradeId = null) =>
        new(tradeId ?? Guid.NewGuid(), ChristmasCall, side, quantity, price, Now, new TradeOrigin(Guid.NewGuid(), "client-1", 1));

    [Fact]
    public async Task A_trade_opens_the_position_of_its_option()
    {
        var book = new PositionBookForTests();

        var outcome = await new BookExecutedTrade(book).BookAsync(Trade(DeskSide.Sell, 2m, 3_000m), TestContext.Current.CancellationToken);

        outcome.ShouldBe(BookingOutcome.Booked);
        var position = (await book.FindAsync(ChristmasCall.OptionId, TestContext.Current.CancellationToken))!;
        (position.NetQuantity, position.AverageOpenPrice).ShouldBe((-2m, 3_000m));
    }

    [Fact]
    public async Task The_same_trade_delivered_twice_is_booked_once()
    {
        var book = new PositionBookForTests();
        var trade = Trade(DeskSide.Sell, 2m, 3_000m);
        var booking = new BookExecutedTrade(book);

        await booking.BookAsync(trade, TestContext.Current.CancellationToken);
        var again = await booking.BookAsync(trade, TestContext.Current.CancellationToken);

        again.ShouldBe(BookingOutcome.AlreadyBooked);
        (await book.FindAsync(ChristmasCall.OptionId, TestContext.Current.CancellationToken))!.NetQuantity.ShouldBe(-2m);
    }

    [Fact]
    public async Task A_trade_another_instance_booked_first_is_reported_as_already_booked()
    {
        var book = new PositionBookForTests { AnotherInstanceBooksTheSameTradeFirst = true };

        var outcome = await new BookExecutedTrade(book).BookAsync(Trade(DeskSide.Sell, 2m, 3_000m), TestContext.Current.CancellationToken);

        outcome.ShouldBe(BookingOutcome.AlreadyBooked);
    }

    [Fact]
    public async Task A_position_another_instance_changed_meanwhile_is_reloaded_and_booked_again()
    {
        var book = new PositionBookForTests { ConcurrentBookingsToSimulate = 2 };

        var outcome = await new BookExecutedTrade(book).BookAsync(Trade(DeskSide.Buy, 1m, 3_000m), TestContext.Current.CancellationToken);

        outcome.ShouldBe(BookingOutcome.Booked);
        book.ConcurrentBookingsToSimulate.ShouldBe(0);
    }

    [Fact]
    public async Task After_three_conflicts_the_booking_fails_so_the_message_is_delivered_again()
    {
        var book = new PositionBookForTests { ConcurrentBookingsToSimulate = 3 };

        await Should.ThrowAsync<ConcurrentBookingException>(() => new BookExecutedTrade(book).BookAsync(Trade(DeskSide.Buy, 1m, 3_000m), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData("  ", 2)]
    [InlineData(" btc ", 1)]
    [InlineData("ETH", 1)]
    public async Task Positions_are_listed_for_one_underlying_or_all(string? underlyingSymbol, int count)
    {
        var book = new PositionBookForTests();
        var booking = new BookExecutedTrade(book);
        await booking.BookAsync(Trade(DeskSide.Sell, 1m, 3_000m), TestContext.Current.CancellationToken);
        await booking.BookAsync(Trade(DeskSide.Sell, 1m, 200m) with { Option = ChristmasCall with { OptionId = Guid.NewGuid(), UnderlyingSymbol = "ETH" } }, TestContext.Current.CancellationToken);

        var positions = await new BrowsePositions(book).ListAsync(underlyingSymbol, TestContext.Current.CancellationToken);

        positions.Count.ShouldBe(count);
    }

    [Theory]
    [InlineData(typeof(BookExecutedTrade))]
    [InlineData(typeof(BrowsePositions))]
    public void Every_use_case_is_registered_once_per_request(Type useCase) =>
        new ServiceCollection().AddPositionsUseCases()
            .ShouldContain(descriptor => descriptor.ServiceType == useCase && descriptor.Lifetime == ServiceLifetime.Scoped);
}
