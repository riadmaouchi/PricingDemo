namespace Positions.UseCases.Tests;

public sealed class ReadBookedTradesTests
{
    private static readonly DateTimeOffset From = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly ClientTradeBooked Booked = new(Guid.NewGuid(), "BTC", -2m, 1_500m);

    private sealed class OneBookedTrade : IBookedTrades
    {
        public IAsyncEnumerable<ClientTradeBooked> ListClientTradesAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            new[] { Booked }.ToAsyncEnumerable();
    }

    private readonly ReadBookedTrades reading = new(new OneBookedTrade());

    [Fact]
    public async Task A_month_of_trades_is_read()
    {
        var trades = await reading.ReadAsync(From, From.AddDays(31), TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);

        trades.ShouldBe([Booked]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData((31 * 24) + 1)]
    public void A_period_that_is_empty_or_longer_than_a_month_is_refused(int hours) =>
        Should.Throw<ArgumentOutOfRangeException>(() => reading.ReadAsync(From, From.AddHours(hours), TestContext.Current.CancellationToken)).Message.ShouldContain("31 days");
}
