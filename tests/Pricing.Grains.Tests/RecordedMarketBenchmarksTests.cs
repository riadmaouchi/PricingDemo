using Grpc.Core;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Quoting.Adapters;
using Quoting.Entities;

namespace Pricing.Grains.Tests;

public sealed class RecordedMarketBenchmarksTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private sealed class AskedPeriods : MarketHistoryService.MarketHistoryServiceClient
    {
        public List<GetPeriodBenchmarkRequest> Requests { get; } = [];

        public Func<GetPeriodBenchmarkRequest, GetPeriodBenchmarkResponse> Answer { get; init; } =
            _ => new GetPeriodBenchmarkResponse { TimeWeightedPrice = 101.25m.ToDecimalValue(), Ticks = 3 };

        public override AsyncUnaryCall<GetPeriodBenchmarkResponse> GetPeriodBenchmarkAsync(GetPeriodBenchmarkRequest request, CallOptions options)
        {
            Requests.Add(request);
            return new(Task.FromResult(Answer(request)), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
        }
    }

    private sealed class WrittenWarnings : ILogger<RecordedMarketBenchmarks>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add($"{logLevel}: {formatter(state, exception)}");
    }

    private static RecordedMarketBenchmarks With(MarketHistoryService.MarketHistoryServiceClient? history) => new(history, NullLogger<RecordedMarketBenchmarks>.Instance);

    [Fact]
    public async Task The_benchmark_of_a_period_is_read_from_the_history_for_that_underlying_and_period()
    {
        var history = new AskedPeriods();

        (await With(history).TimeWeightedPriceAsync("BTC", Start, Start.AddMinutes(5))).ShouldBe(101.25m);

        var asked = history.Requests.ShouldHaveSingleItem();
        (asked.UnderlyingSymbol, asked.From.ToDateTimeOffset(), asked.Before.ToDateTimeOffset()).ShouldBe(("BTC", Start, Start.AddMinutes(5)));
    }

    [Fact]
    public async Task A_period_longer_than_a_reading_is_read_over_its_last_month()
    {
        var history = new AskedPeriods();

        await With(history).TimeWeightedPriceAsync("BTC", Start, Start.Add(RecordedMarketBenchmarks.LongestReading).AddDays(1));
        await With(history).TimeWeightedPriceAsync("BTC", Start, Start.Add(RecordedMarketBenchmarks.LongestReading));

        history.Requests.Select(request => request.From.ToDateTimeOffset()).ShouldBe([Start.AddDays(1), Start]);
    }

    [Fact]
    public async Task Nothing_is_read_without_a_history_an_empty_period_or_a_tick_and_an_unreachable_history_answers_nothing()
    {
        var history = new AskedPeriods();
        var unreachable = new AskedPeriods { Answer = _ => throw new RpcException(new Status(StatusCode.Unavailable, "down")) };
        var empty = new AskedPeriods { Answer = _ => new GetPeriodBenchmarkResponse { Ticks = 0 } };
        var priceWithoutTicks = new AskedPeriods { Answer = _ => new GetPeriodBenchmarkResponse { TimeWeightedPrice = 1m.ToDecimalValue(), Ticks = 0 } };

        (await With(null).TimeWeightedPriceAsync("BTC", Start, Start.AddMinutes(1))).ShouldBeNull();
        (await With(history).TimeWeightedPriceAsync("BTC", Start, Start)).ShouldBeNull();
        (await With(history).TimeWeightedPriceAsync("BTC", Start.AddMinutes(1), Start)).ShouldBeNull();
        history.Requests.ShouldBeEmpty();
        var warnings = new WrittenWarnings();
        (await new RecordedMarketBenchmarks(unreachable, warnings).TimeWeightedPriceAsync("BTC", Start, Start.AddMinutes(1))).ShouldBeNull();
        warnings.Lines.ShouldHaveSingleItem().ShouldBe("Warning: The market history gave no benchmark of BTC (Unavailable); the hedge order keeps its own samples");
        (await With(empty).TimeWeightedPriceAsync("BTC", Start, Start.AddMinutes(1))).ShouldBeNull();
        (await With(priceWithoutTicks).TimeWeightedPriceAsync("BTC", Start, Start.AddMinutes(1))).ShouldBeNull();
    }

    [Fact]
    public async Task The_spot_of_a_period_is_read_tick_by_tick_from_the_history()
    {
        var samples = await With(new RecordedMarketForTests()).SpotSamplesAsync(RecordedMarketForTests.RecordedUnderlying, Start, Start.AddMinutes(1), TestContext.Current.CancellationToken);

        samples.ShouldNotBeNull().Select(sample => (sample.At, sample.Price, sample.Volume)).ShouldBe(
        [
            (Start, RecordedMarketForTests.RecordedTimeWeightedPrice, 0m),
            (Start.AddSeconds(30), RecordedMarketForTests.RecordedTimeWeightedPrice, 0m),
        ]);
    }

    [Fact]
    public async Task The_volume_of_a_period_is_read_second_by_second_from_the_history_or_not_at_all()
    {
        var history = With(new RecordedMarketForTests());

        (await history.TradedSecondsAsync(RecordedMarketForTests.RecordedUnderlying, Start, Start.AddMinutes(1), TestContext.Current.CancellationToken)).ShouldBe(
        [
            new MarketSample(Start, RecordedMarketForTests.RecordedVolumeWeightedPrice, RecordedMarketForTests.RecordedVolumePerSecond),
            new MarketSample(Start.AddSeconds(30), RecordedMarketForTests.RecordedVolumeWeightedPrice, RecordedMarketForTests.RecordedVolumePerSecond),
        ]);
        (await history.TradedSecondsAsync(RecordedMarketForTests.UnreachableUnderlying, Start, Start.AddMinutes(1), TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task The_volume_profile_adds_the_days_the_history_answers_and_is_missing_without_any_volume()
    {
        var history = With(new RecordedMarketForTests());
        var token = TestContext.Current.CancellationToken;

        (await history.VolumeProfileAsync(RecordedMarketForTests.RecordedUnderlying, Start, Start.AddMinutes(10), token))!.Weights.ShouldBe([15m, 5m]);
        (await history.VolumeProfileAsync("QUIETCOIN", Start, Start.AddMinutes(10), token)).ShouldBeNull();
        (await history.VolumeProfileAsync(RecordedMarketForTests.UnreachableUnderlying, Start, Start.AddMinutes(10), token)).ShouldBeNull();
        (await history.VolumeProfileAsync(RecordedMarketForTests.RecordedUnderlying, Start, Start, token)).ShouldBeNull();
        (await history.VolumeProfileAsync(RecordedMarketForTests.RecordedUnderlying, Start, Start.Add(RecordedMarketBenchmarks.LongestReading).AddTicks(1), token)).ShouldBeNull();
        (await With(null).VolumeProfileAsync(RecordedMarketForTests.RecordedUnderlying, Start, Start.AddMinutes(10), token)).ShouldBeNull();
    }

    [Fact]
    public async Task Only_the_last_spot_of_each_second_is_kept_so_a_busy_day_stays_small() =>
        (await With(new RecordedMarketForTests()).SpotSamplesAsync(RecordedMarketForTests.BusyUnderlying, Start, Start.AddSeconds(3), TestContext.Current.CancellationToken)).ShouldBe(
        [
            new MarketSample(Start.AddMilliseconds(800), 102m, 0m),
            new MarketSample(Start.AddMilliseconds(1_600), 104m, 0m),
            new MarketSample(Start.AddMilliseconds(2_800), 107m, 0m),
        ]);

    [Fact]
    public async Task No_spot_is_read_without_a_history_for_an_empty_or_too_long_period_or_from_an_unreachable_history()
    {
        var history = With(new RecordedMarketForTests());

        (await With(null).SpotSamplesAsync("BTC", Start, Start.AddMinutes(1), TestContext.Current.CancellationToken)).ShouldBeNull();
        (await history.SpotSamplesAsync(RecordedMarketForTests.RecordedUnderlying, Start, Start, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await history.SpotSamplesAsync(RecordedMarketForTests.RecordedUnderlying, Start, Start.Add(RecordedMarketBenchmarks.LongestReading).AddTicks(1), TestContext.Current.CancellationToken)).ShouldBeNull();
        (await history.SpotSamplesAsync(RecordedMarketForTests.RecordedUnderlying, Start.AddDays(1), Start.AddDays(1).Add(RecordedMarketBenchmarks.LongestReading), TestContext.Current.CancellationToken)).ShouldNotBeNull();
        (await history.SpotSamplesAsync(RecordedMarketForTests.UnreachableUnderlying, Start, Start.AddMinutes(1), TestContext.Current.CancellationToken)).ShouldBeNull();
    }
}
