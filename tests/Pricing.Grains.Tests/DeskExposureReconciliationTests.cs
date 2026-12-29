using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Quoting.Adapters;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.Grains;
using Quoting.UseCases;

namespace Pricing.Grains.Tests;

public sealed class DeskExposureReconciliationTests : IAsyncDisposable
{
    private static readonly Guid Option = Guid.NewGuid();
    private static readonly DateOnly Expiry = new(2027, 1, 29);

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero));
    private readonly ServiceProvider services = new ServiceCollection().AddMetrics().AddSingleton<QuotingMetrics>().BuildServiceProvider();
    private readonly BookForTests book = new();
    private readonly LogForTests log = new();
    private decimal unitsHeld = -2m;

    private sealed class BookForTests : IPositionsOfTheBook
    {
        private int readings;

        public decimal Units { get; set; } = -2m;

        public bool IsAway { get; set; }

        public int Readings => readings;

        public Task<IReadOnlyList<BookedOption>> ListOpenAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref readings);
            return IsAway ? throw new InvalidOperationException("positions away") : Task.FromResult<IReadOnlyList<BookedOption>>([new(Option, "BTC", Expiry, Units)]);
        }
    }

    private sealed class LogForTests : ILogger<DeskExposureReconciliation>
    {
        public ConcurrentQueue<LogLevel> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Lines.Enqueue(logLevel);
    }

    public ValueTask DisposeAsync() => services.DisposeAsync();

    private DeskExposureReconciliation Reconciliation(IPositionsOfTheBook? positions) => new(
            positions,
            () => Task.FromResult<IReadOnlyList<DeskChainGreeks>>([new DeskChainGreeks("BTC", Expiry, 0m, 0m, [new DeskHeldUnits(Option, unitsHeld)])]),
            new ListedProductExpirySchedule(),
            services.GetRequiredService<QuotingMetrics>(),
            clock,
            log);

    private int[] GapsMeasured()
    {
        var measured = new List<int>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, listening) =>
        {
            if (instrument.Name == "quoting.exposure.gaps" && ReferenceEquals(instrument.Meter.Scope, services.GetRequiredService<IMeterFactory>()))
            {
                listening.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<int>((_, gaps, _, _) => measured.Add(gaps));
        listener.Start();
        listener.RecordObservableInstruments();
        return [.. measured];
    }

    [Fact]
    public async Task A_gap_is_told_once_it_lasts_two_rounds_and_is_forgotten_once_closed()
    {
        using var reconciliation = Reconciliation(book);
        GapsMeasured().ShouldBeEmpty();

        await reconciliation.ReconcileAsync(book, TestContext.Current.CancellationToken);
        GapsMeasured().ShouldBe([0]);

        unitsHeld = -5m;
        await reconciliation.ReconcileAsync(book, TestContext.Current.CancellationToken);
        GapsMeasured().ShouldBe([0]);
        log.Lines.ShouldBeEmpty();

        (book.Units, unitsHeld) = (-3m, -6m);
        await reconciliation.ReconcileAsync(book, TestContext.Current.CancellationToken);
        GapsMeasured().ShouldBe([1]);
        log.Lines.ShouldBe([LogLevel.Error]);

        unitsHeld = -3m;
        await reconciliation.ReconcileAsync(book, TestContext.Current.CancellationToken);
        GapsMeasured().ShouldBe([0]);
    }

    [Fact]
    public async Task Positions_that_do_not_answer_are_asked_again_at_the_next_round()
    {
        using var reconciliation = Reconciliation(book);
        book.IsAway = true;

        await reconciliation.ReconcileAsync(book, TestContext.Current.CancellationToken);
        GapsMeasured().ShouldBeEmpty();
        log.Lines.ShouldBe([LogLevel.Warning]);

        book.IsAway = false;
        await reconciliation.ReconcileAsync(book, TestContext.Current.CancellationToken);
        GapsMeasured().ShouldBe([0]);
    }

    [Fact]
    public async Task The_positions_are_read_round_after_round_while_the_silo_runs()
    {
        using var reconciliation = Reconciliation(book);
        await reconciliation.StartAsync(TestContext.Current.CancellationToken);

        while (book.Readings < 2)
        {
            clock.Advance(DeskExposureReconciliation.ReconciliationInterval);
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestContext.Current.CancellationToken);
        }

        await reconciliation.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Without_positions_to_read_nothing_is_compared()
    {
        using var reconciliation = Reconciliation(null);
        await reconciliation.StartAsync(TestContext.Current.CancellationToken);

        await reconciliation.ExecuteTask.ShouldNotBeNull().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        GapsMeasured().ShouldBeEmpty();
    }
}
