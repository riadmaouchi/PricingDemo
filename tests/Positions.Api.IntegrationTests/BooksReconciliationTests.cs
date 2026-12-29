using Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Positions.Adapters.Persistence;
using Positions.Entities;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Api.IntegrationTests;

public sealed class BooksReconciliationTests(PositionsApiFactory factory) : IClassFixture<PositionsApiFactory>, IAsyncLifetime
{
    private static readonly DateOnly Expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
    private static readonly DateTimeOffset TwoHoursAgo = TestClock.Current.GetUtcNow().AddHours(-2);

    public ValueTask InitializeAsync() => new(factory.ResetDatabaseAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static PositionedOption Option() => new(Guid.NewGuid(), "BTC", Expiry, 62_000m, OptionRight.Call);

    private async Task InScopeAsync(Func<IServiceProvider, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await work(scope.ServiceProvider);
    }

    private Task BookAsync(PositionedOption option, Guid requestId, DeskSide side, decimal quantity) =>
        InScopeAsync(services => services.GetRequiredService<BookExecutedTrade>()
            .BookAsync(new BookedTrade(Guid.CreateVersion7(), option, side, quantity, 100m, TwoHoursAgo, new TradeOrigin(requestId, "client-1", 1)), TestContext.Current.CancellationToken));

    private Task SettleAsync(Guid requestId, params (PositionedOption Option, decimal DeskQuantity)[] legs) =>
        InScopeAsync(services => services.GetRequiredService<ISettledTrades>()
            .RecordAsync([.. legs.Select(leg => new SettledTradeLeg(requestId, leg.Option.OptionId, leg.DeskQuantity, TwoHoursAgo))], TestContext.Current.CancellationToken));

    private async Task<IReadOnlyList<BookGap>> GapsAsync()
    {
        IReadOnlyList<BookGap> gaps = [];
        await InScopeAsync(async services => gaps = await services.GetRequiredService<ReconcileTheBooks>().FindGapsAsync(TestContext.Current.CancellationToken));
        return gaps;
    }

    [Fact]
    public async Task Books_that_agree_have_no_gap_and_each_disagreement_is_found()
    {
        var (near, far) = (Option(), Option());
        var (agreed, lost, never) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await SettleAsync(agreed, (near, -1.5m), (far, 3m));
        await SettleAsync(agreed, (near, -1.5m), (far, 3m));
        await BookAsync(near, agreed, DeskSide.Sell, 1.5m);
        await BookAsync(far, agreed, DeskSide.Buy, 3m);

        (await GapsAsync()).ShouldBeEmpty();

        await SettleAsync(lost, (near, 2m));
        await BookAsync(far, never, DeskSide.Sell, 1m);
        await InScopeAsync(services => services.GetRequiredService<PositionsDbContext>().OptionPositions
            .Where(position => position.OptionId == near.OptionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(position => position.NetQuantity, 7m), TestContext.Current.CancellationToken));

        (await GapsAsync()).ShouldBe(
            [
                new BookGap(BookGapKind.TradeNotBooked, near.OptionId, lost, 2m, 0m),
                new BookGap(BookGapKind.TradeNeverSettled, far.OptionId, never, 0m, -1m),
                new BookGap(BookGapKind.PositionApartFromItsTrades, near.OptionId, null, -1.5m, 7m),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public async Task A_settled_request_read_from_the_broker_is_compared_with_the_trades_booked()
    {
        var option = Option();
        var requestId = Guid.NewGuid();
        var settled = new QuoteRequestSettled(
            requestId, "client-1", "Call", [new SettledRequestLeg(option.OptionId, "BTC", Expiry, 62_000m, "Call", 1, "Buy")],
            2m, TwoHoursAgo, TwoHoursAgo, "Accepted", Guid.NewGuid(), "Buy", 100m, null, []);

        await factory.Services.GetRequiredService<IMessagePublisher>()
            .PublishIdempotentlyAsync(QuotingTopics.RequestsSettled, requestId.ToString(), requestId.ToString(), settled, TestContext.Current.CancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        IReadOnlyList<BookGap> gaps;
        while ((gaps = await GapsAsync()).Count == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }

        gaps.ShouldBe([new BookGap(BookGapKind.TradeNotBooked, option.OptionId, requestId, -2m, 0m)]);
    }
}
