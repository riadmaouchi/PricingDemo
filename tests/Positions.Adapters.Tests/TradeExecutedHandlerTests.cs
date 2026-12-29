using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Positions.Entities;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Adapters.Tests;

public sealed class TradeExecutedHandlerTests
{
    private static readonly DateTimeOffset ExecutedAt = new(2026, 12, 19, 14, 0, 0, TimeSpan.Zero);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class InMemoryPositionBook : IPositionBook
    {
        private readonly Dictionary<Guid, OptionPosition> positions = [];
        private readonly HashSet<Guid> booked = [];

        public Task<bool> HasBookedAsync(Guid tradeId, CancellationToken cancellationToken) => Task.FromResult(booked.Contains(tradeId));

        public Task<OptionPosition?> FindAsync(Guid optionId, CancellationToken cancellationToken) => Task.FromResult(positions.GetValueOrDefault(optionId));

        public Task SaveAsync(OptionPosition position, BookedTrade trade, CancellationToken cancellationToken)
        {
            positions[position.Option.OptionId] = position;
            booked.Add(trade.TradeId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OptionMovement>> ListMovementsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<OptionPosition>> ListAsync(string? underlyingSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OptionPosition>>([.. positions.Values]);
    }

    private static TradeExecuted Trade(Guid tradeId) =>
        new(tradeId, Guid.NewGuid(), "client-1", Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 100_000m, "Call", "Buy", 1m, 2_500m, 1, ExecutedAt);

    [Theory]
    [InlineData("SPX", 100)]
    [InlineData(" spx ", 100)]
    [InlineData("BTC", 1)]
    public void A_trade_is_booked_with_the_size_of_the_contract_of_its_product(string underlyingSymbol, int units) =>
        TradeExecutedHandler.ToBookedTrade(Trade(Guid.NewGuid()) with { UnderlyingSymbol = underlyingSymbol }).Option.ContractMultiplier.ShouldBe(units);

    [Fact]
    public async Task A_booked_trade_records_the_time_since_its_execution_and_a_duplicate_records_nothing()
    {
        using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var meters = services.GetRequiredService<IMeterFactory>();
        var delays = new ConcurrentQueue<double>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, meters) && instrument.Name == "positions.booking.delay")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((_, value, _, _) => delays.Enqueue(value));
        listener.Start();
        var book = new InMemoryPositionBook();
        var handler = new TradeExecutedHandler(new BookExecutedTrade(book), new PositionsMetrics(meters), new FixedTime(ExecutedAt.AddMilliseconds(1_500)));
        var trade = Trade(Guid.NewGuid());

        await handler.HandleAsync(trade, TestContext.Current.CancellationToken);
        await handler.HandleAsync(trade, TestContext.Current.CancellationToken);

        delays.ShouldBe([1.5]);
    }

    [Fact]
    public async Task A_trade_stamped_after_the_clock_of_the_positions_records_no_negative_delay()
    {
        using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var meters = services.GetRequiredService<IMeterFactory>();
        var delays = new ConcurrentQueue<double>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, meters))
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((_, value, _, _) => delays.Enqueue(value));
        listener.Start();
        var handler = new TradeExecutedHandler(new BookExecutedTrade(new InMemoryPositionBook()), new PositionsMetrics(meters), new FixedTime(ExecutedAt.AddSeconds(-2)));

        await handler.HandleAsync(Trade(Guid.NewGuid()), TestContext.Current.CancellationToken);

        delays.ShouldBe([0d]);
    }
}
