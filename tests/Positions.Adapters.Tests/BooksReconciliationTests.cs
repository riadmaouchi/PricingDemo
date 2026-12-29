using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Positions.Adapters.Reconciliation;
using Positions.Adapters.Settlement;
using Positions.Entities;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Adapters.Tests;

public sealed class BooksReconciliationTests
{
    private static readonly DateTimeOffset SettledAt = new(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Near = Guid.NewGuid();
    private static readonly Guid Far = Guid.NewGuid();

    private sealed class SettledTradesForTests(bool isAway = false) : ISettledTrades
    {
        public List<SettledTradeLeg> Recorded { get; } = [];

        public Task RecordAsync(IReadOnlyList<SettledTradeLeg> legs, CancellationToken cancellationToken)
        {
            Recorded.AddRange(legs);
            return Task.CompletedTask;
        }

        public Task<DateTimeOffset?> FirstSettledAtAsync(CancellationToken cancellationToken) => Task.FromResult<DateTimeOffset?>(null);

        public Task<IReadOnlyList<SettledLegBooking>> ListSettledLegsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            isAway ? throw new InvalidOperationException("database away") : Task.FromResult<IReadOnlyList<SettledLegBooking>>([new(Guid.NewGuid(), Near, -2m, null), new(Guid.NewGuid(), Far, 1m, 1m)]);

        public Task<IReadOnlyList<UnsettledBooking>> ListUnsettledBookingsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<PositionAgainstItsTrades>> ListPositionsApartFromTheirTradesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PositionAgainstItsTrades>>([]);
    }

    private sealed class EmptyBook : IPositionBook
    {
        public Task<bool> HasBookedAsync(Guid tradeId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<OptionPosition?> FindAsync(Guid optionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveAsync(OptionPosition position, BookedTrade trade, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<OptionPosition>> ListAsync(string? underlyingSymbol, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<OptionPosition>>([]);

        public Task<IReadOnlyList<OptionMovement>> ListMovementsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class LogForTests : ILogger<BooksReconciliationService>
    {
        public ConcurrentQueue<(LogLevel Level, string Text)> Lines { get; } = [];

        public TaskCompletionSource Written { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Lines.Enqueue((logLevel, $"{formatter(state, exception)} {exception}"));
            Written.TrySetResult();
        }
    }

    private static QuoteRequestSettled Settled(string? side, params (Guid OptionId, int Ratio, string Direction)[] legs) =>
        new(
            Guid.NewGuid(), "client-1", "Calendar",
            [.. legs.Select(leg => new SettledRequestLeg(leg.OptionId, "BTC", new DateOnly(2027, 1, 29), 60_000m, "Call", leg.Ratio, leg.Direction))],
            2.5m, SettledAt.AddMinutes(-1), SettledAt, side is null ? "Expired" : "Accepted", side is null ? null : Guid.NewGuid(), side, side is null ? null : 100m, null, []);

    [Theory]
    [InlineData("Buy", -2.5, 5)]
    [InlineData("Sell", 2.5, -5)]
    public async Task The_desk_takes_the_other_side_of_each_leg_of_a_package(string packageSide, double nearQuantity, double farQuantity)
    {
        var settledTrades = new SettledTradesForTests();
        var settled = Settled(packageSide, (Near, 1, "Buy"), (Far, 2, "Sell"));

        await new QuoteRequestSettledHandler(settledTrades).HandleAsync(settled, TestContext.Current.CancellationToken);

        settledTrades.Recorded.ShouldBe([new(settled.RequestId, Near, (decimal)nearQuantity, SettledAt), new(settled.RequestId, Far, (decimal)farQuantity, SettledAt)]);
    }

    [Fact]
    public async Task A_request_that_ended_without_a_trade_is_not_recorded()
    {
        var settledTrades = new SettledTradesForTests();

        await new QuoteRequestSettledHandler(settledTrades).HandleAsync(Settled(null, (Near, 1, "Buy")), TestContext.Current.CancellationToken);

        settledTrades.Recorded.ShouldBeEmpty();
    }

    [Fact]
    public async Task Gaps_are_logged_one_by_one_and_measured_by_kind()
    {
        var (log, gaps, reconciliations) = await ReconciledOnceAsync(new SettledTradesForTests());

        log.Lines.Select(line => line.Level).ShouldBe([LogLevel.Error], string.Join(" | ", log.Lines));
        log.Lines.Single().Text.ShouldContain($"TradeNotBooked: option {Near}");
        gaps.ShouldBe(Enum.GetNames<BookGapKind>().ToDictionary(kind => kind, kind => kind == "TradeNotBooked" ? 1 : 0), ignoreOrder: true);
        reconciliations.ShouldBe(1);
    }

    [Fact]
    public async Task A_reconciliation_that_fails_measures_nothing_and_never_stops_the_host()
    {
        var (log, gaps, reconciliations) = await ReconciledOnceAsync(new SettledTradesForTests(isAway: true));

        log.Lines.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
        gaps.ShouldBeEmpty();
        reconciliations.ShouldBe(0);
    }

    private static async Task<(LogForTests Log, Dictionary<string, int> Gaps, long Reconciliations)> ReconciledOnceAsync(SettledTradesForTests settledTrades)
    {
        await using var services = new ServiceCollection()
            .AddMetrics()
            .AddSingleton<PositionsMetrics>()
            .AddSingleton<ISettledTrades>(settledTrades)
            .AddSingleton<IPositionBook>(new EmptyBook())
            .AddSingleton<IOptionExpirySchedule, ListedProductExpirySchedule>()
            .AddSingleton<TimeProvider>(TestClock.Current)
            .AddPositionsUseCases()
            .BuildServiceProvider();
        var meters = services.GetRequiredService<IMeterFactory>();
        var gaps = new Dictionary<string, int>();
        var reconciliations = new ConcurrentQueue<long>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, meters) && instrument.Name.StartsWith("positions.reconciliation", StringComparison.Ordinal))
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<int>((_, value, tags, _) => gaps[(string)tags[0].Value!] = value);
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => reconciliations.Enqueue(value));
        listener.Start();
        var log = new LogForTests();
        using var service = new BooksReconciliationService(services.GetRequiredService<IServiceScopeFactory>(), services.GetRequiredService<PositionsMetrics>(), TestClock.Current, log);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await log.Written.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await service.StopAsync(TestContext.Current.CancellationToken);
        service.ExecuteTask!.IsFaulted.ShouldBeFalse();
        listener.RecordObservableInstruments();
        return (log, gaps, reconciliations.Sum());
    }
}
