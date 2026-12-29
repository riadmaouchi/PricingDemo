using Microsoft.Extensions.Time.Testing;
using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class ReconcileWithTheBookTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    private readonly TradeSettlementsForTests settlements = new();
    private readonly TradesOfTheBookForTests book = new();

    private sealed class TradesOfTheBookForTests : ITradesOfTheBook
    {
        public List<DeskTrade> Trades { get; } = [];

        public List<(DateTimeOffset From, DateTimeOffset Before)> PeriodsRead { get; } = [];

        public Task<IReadOnlyList<DeskTrade>> ListAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
        {
            PeriodsRead.Add((from, before));
            return Task.FromResult<IReadOnlyList<DeskTrade>>(Trades);
        }
    }

    private Task<IReadOnlyList<LedgerGap>> FindGapsAsync() =>
        new ReconcileWithTheBook(book, settlements, new FakeTimeProvider(Now)).FindGapsAsync(TestContext.Current.CancellationToken);

    private TradeSettlement Kept(TimeSpan age)
    {
        var settlement = TradeSettlement.WithTheDesk(Guid.NewGuid(), "client-1", true, new DeliveredOption(Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 62_000m, "Call"), 1m, 100m, Now - age);
        settlements.Registered.Add(settlement);
        return settlement;
    }

    [Fact]
    public async Task The_last_seven_days_are_compared_except_the_last_hour()
    {
        Kept(TimeSpan.FromDays(30));
        Kept(TimeSpan.FromMinutes(5));
        var recent = Kept(TimeSpan.FromDays(2));
        var lost = new DeskTrade(Guid.NewGuid(), 1m, 50m);
        book.Trades.AddRange([DeskTrade.Of(recent), lost]);

        var gaps = await FindGapsAsync();

        gaps.ShouldBe([new LedgerGap(LedgerGapKind.TradeNotInTheLedger, lost.TradeId, lost, null)]);
        book.PeriodsRead.ShouldBe([(Now.AddDays(-7), Now.AddHours(-1))]);
    }

    [Fact]
    public async Task Trades_older_than_the_first_one_the_ledger_received_are_not_asked_to_it()
    {
        var first = Kept(TimeSpan.FromDays(2));
        book.Trades.Add(DeskTrade.Of(first));

        (await FindGapsAsync()).ShouldBeEmpty();

        book.PeriodsRead.ShouldBe([(first.TradedAt, Now.AddHours(-1))]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(59)]
    [InlineData(60)]
    public async Task A_ledger_whose_first_trade_is_too_recent_has_nothing_to_compare(int? minutesSinceTheFirstTrade)
    {
        if (minutesSinceTheFirstTrade is { } minutes)
        {
            Kept(TimeSpan.FromMinutes(minutes));
        }

        (await FindGapsAsync()).ShouldBeEmpty();

        book.PeriodsRead.ShouldBeEmpty();
    }
}
