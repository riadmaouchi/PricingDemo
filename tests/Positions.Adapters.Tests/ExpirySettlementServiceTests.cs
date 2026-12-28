using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Positions.Adapters.Settlement;
using Positions.Entities;
using Positions.UseCases;

namespace Positions.Adapters.Tests;

public sealed class ExpirySettlementServiceTests
{
    private static readonly PositionedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, OptionRight.Call);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class OnePositionBook(bool failsToList) : IPositionBook
    {
        private OptionPosition position = OptionPosition.Restore(ChristmasCall, 1m, 500m, 0m, 1, null, 1);

        public TaskCompletionSource<BookedTrade> Settled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Listed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> HasBookedAsync(Guid tradeId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<OptionPosition?> FindAsync(Guid optionId, CancellationToken cancellationToken) => Task.FromResult<OptionPosition?>(position);

        public Task SaveAsync(OptionPosition saved, BookedTrade trade, CancellationToken cancellationToken)
        {
            position = saved;
            Settled.TrySetResult(trade);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OptionMovement>> ListMovementsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<OptionPosition>> ListAsync(string? underlyingSymbol, CancellationToken cancellationToken)
        {
            Listed.TrySetResult();
            return failsToList ? throw new InvalidOperationException("database away") : Task.FromResult<IReadOnlyList<OptionPosition>>([position]);
        }
    }

    private sealed class DeliveredAt(decimal price) : IDeliveryPrices
    {
        public Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken) => Task.FromResult<decimal?>(price);
    }

    private static ExpirySettlementService ServiceOver(OnePositionBook book)
    {
        var services = new ServiceCollection()
            .AddSingleton<IPositionBook>(book)
            .AddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>()
            .AddSingleton<IDeliveryPrices>(new DeliveredAt(63_000m))
            .AddSingleton<TimeProvider>(new FixedTime(new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero)))
            .AddPositionsUseCases()
            .BuildServiceProvider();
        return new ExpirySettlementService(services.GetRequiredService<IServiceScopeFactory>(), TestClock.Current, NullLogger<ExpirySettlementService>.Instance);
    }

    [Fact]
    public async Task Expired_positions_are_settled_as_soon_as_the_service_starts()
    {
        var book = new OnePositionBook(failsToList: false);
        using var service = ServiceOver(book);

        await service.StartAsync(TestContext.Current.CancellationToken);
        var settlement = await book.Settled.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await service.StopAsync(TestContext.Current.CancellationToken);

        (settlement.TradeId, settlement.Price, settlement.ExecutedAt).ShouldBe((ExpirySettlement.SettlementIdOf(ChristmasCall), 1_000m, new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task A_round_that_fails_is_logged_and_never_stops_the_host()
    {
        var book = new OnePositionBook(failsToList: true);
        using var service = ServiceOver(book);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await book.Listed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await service.StopAsync(TestContext.Current.CancellationToken);

        book.Settled.Task.IsCompleted.ShouldBeFalse();
        service.ExecuteTask!.IsFaulted.ShouldBeFalse();
    }
}
