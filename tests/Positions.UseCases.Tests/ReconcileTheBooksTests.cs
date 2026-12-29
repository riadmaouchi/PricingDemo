using Positions.Entities;

namespace Positions.UseCases.Tests;

public sealed class ReconcileTheBooksTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly PositionedOption Call = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 27), 62_000m, OptionRight.Call);
    private static readonly Guid Request = Guid.NewGuid();

    private sealed class SettledTradesForTests : ISettledTrades
    {
        public DateTimeOffset? FirstSettledAt { get; init; }

        public SettledLegBooking[] Legs { get; init; } = [];

        public UnsettledBooking[] Unsettled { get; init; } = [];

        public PositionAgainstItsTrades[] Positions { get; init; } = [];

        public List<(DateTimeOffset From, DateTimeOffset Before)> LegsRead { get; } = [];

        public List<(DateTimeOffset From, DateTimeOffset Before)> BookingsRead { get; } = [];

        public Task RecordAsync(IReadOnlyList<SettledTradeLeg> legs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DateTimeOffset?> FirstSettledAtAsync(CancellationToken cancellationToken) => Task.FromResult(FirstSettledAt);

        public Task<IReadOnlyList<SettledLegBooking>> ListSettledLegsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
        {
            LegsRead.Add((from, before));
            return Task.FromResult<IReadOnlyList<SettledLegBooking>>(Legs);
        }

        public Task<IReadOnlyList<UnsettledBooking>> ListUnsettledBookingsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
        {
            BookingsRead.Add((from, before));
            return Task.FromResult<IReadOnlyList<UnsettledBooking>>(Unsettled);
        }

        public Task<IReadOnlyList<PositionAgainstItsTrades>> ListPositionsApartFromTheirTradesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PositionAgainstItsTrades>>(Positions);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ExpiresAtEight : IOptionExpirySchedule
    {
        public DateTimeOffset ExpiresAt(string underlyingSymbol, DateOnly expiryDate) => new(expiryDate.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero);
    }

    private static Task<IReadOnlyList<BookGap>> GapsOf(SettledTradesForTests settled, PositionBookForTests? book = null, DateTimeOffset? now = null) =>
        new ReconcileTheBooks(settled, book ?? new PositionBookForTests(), new ExpiresAtEight(), new FixedTime(now ?? Now)).FindGapsAsync(TestContext.Current.CancellationToken);

    private static async Task<PositionBookForTests> HoldingAsync(params DeskSide[] sides)
    {
        var book = new PositionBookForTests();
        foreach (var side in sides)
        {
            await new BookExecutedTrade(book).BookAsync(new BookedTrade(Guid.NewGuid(), Call, side, 1m, 500m, Now.AddDays(-3), new TradeOrigin(Request, "client-1", 1)), TestContext.Current.CancellationToken);
        }

        return book;
    }

    [Fact]
    public async Task Trades_booked_as_the_desk_settled_them_leave_no_gap()
    {
        var settled = new SettledTradesForTests
        {
            FirstSettledAt = Now.AddDays(-1),
            Legs = [new(Request, Call.OptionId, -2m, -2.0m)],
            Positions = [new(Call.OptionId, 3m, 3.0m)],
        };

        (await GapsOf(settled)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Each_kind_of_gap_is_told_with_its_request_and_both_quantities()
    {
        var other = Guid.NewGuid();
        var settled = new SettledTradesForTests
        {
            FirstSettledAt = Now.AddDays(-1),
            Legs = [new(Request, Call.OptionId, -2m, null), new(Request, other, 4m, 3m)],
            Unsettled = [new(Request, other, 1m)],
            Positions = [new(other, 5m, 6m)],
        };

        (await GapsOf(settled)).ShouldBe(
        [
            new BookGap(BookGapKind.TradeNotBooked, Call.OptionId, Request, -2m, 0m),
            new BookGap(BookGapKind.TradeBookedDifferently, other, Request, 4m, 3m),
            new BookGap(BookGapKind.TradeNeverSettled, other, Request, 0m, 1m),
            new BookGap(BookGapKind.PositionApartFromItsTrades, other, null, 6m, 5m),
        ]);
    }

    [Fact]
    public async Task Seven_days_are_compared_except_the_last_hour_whose_messages_may_be_on_their_way()
    {
        var settled = new SettledTradesForTests { FirstSettledAt = Now.AddDays(-30) };

        await GapsOf(settled);

        settled.LegsRead.ShouldBe([(Now.AddDays(-7), Now.AddHours(-1))]);
        settled.BookingsRead.ShouldBe([(Now.AddDays(-7), Now.AddHours(-1))]);
    }

    [Fact]
    public async Task Trades_booked_before_the_first_settled_request_known_are_never_called_unsettled()
    {
        var recent = new SettledTradesForTests { FirstSettledAt = Now.AddDays(-2) };
        var none = new SettledTradesForTests();

        await GapsOf(recent);
        await GapsOf(none);

        recent.BookingsRead.ShouldBe([(Now.AddDays(-2), Now.AddHours(-1))]);
        none.BookingsRead.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_position_still_open_two_days_after_its_expiry_is_a_gap()
    {
        var expiredTwoDaysAgo = new DateTimeOffset(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);

        (await GapsOf(new SettledTradesForTests(), await HoldingAsync(DeskSide.Buy), expiredTwoDaysAgo)).ShouldBe([new BookGap(BookGapKind.ExpiredPositionNotSettled, Call.OptionId, null, 0m, 1m)]);
        (await GapsOf(new SettledTradesForTests(), await HoldingAsync(DeskSide.Buy), expiredTwoDaysAgo.AddTicks(-1))).ShouldBeEmpty();
        (await GapsOf(new SettledTradesForTests(), await HoldingAsync(DeskSide.Buy, DeskSide.Sell), expiredTwoDaysAgo)).ShouldBeEmpty();
    }
}
