using MarketHistory.Entities;
using MarketHistory.UseCases;

namespace MarketHistory.Tests;

public sealed class ArchiveFinishedMarketDaysTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 0, 30, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class History(params RecordedSpotTick[] ticks) : IMarketHistory
    {
        public List<(DateTimeOffset From, DateTimeOffset Before)> DaysAsked { get; } = [];

        public Task<IReadOnlyList<RecordedOptionQuote>> LatestOptionQuotesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset after, DateTimeOffset until, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<RecordedOptionQuote> OptionChainSamplesAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<RecordedSpotTick> LastSpotTickOfEachSecondAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PeriodBenchmark> BenchmarkAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RecordedSpotTick>> SpotTicksAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RecordedSpotTick>>([.. ticks.Where(tick => tick.UnderlyingSymbol == underlyingSymbol && tick.QuotedAt >= from && tick.QuotedAt < before)]);

        public Task<IReadOnlyList<RecordedOptionQuote>> OptionSamplesAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RecordedOptionQuote>>([]);

        public Task<IReadOnlyList<RecordedTradedSecond>> TradedSecondsAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RecordedTradedSecond>>([]);

        public Task<IReadOnlyList<string>> UnderlyingsRecordedAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
        {
            DaysAsked.Add((from, before));
            return Task.FromResult<IReadOnlyList<string>>([.. ticks.Where(tick => tick.QuotedAt >= from && tick.QuotedAt < before).Select(tick => tick.UnderlyingSymbol).Distinct().Order(StringComparer.Ordinal)]);
        }
    }

    private sealed class Archive : IMarketArchive
    {
        public List<MarketArchivePath> Written { get; } = [];

        public Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken) => Task.FromResult(Written.Contains(path));

        public Task WriteSpotTicksAsync(MarketArchivePath path, IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken)
        {
            Written.Add(path);
            return Task.CompletedTask;
        }

        public Task WriteTradedSecondsAsync(MarketArchivePath path, IReadOnlyList<RecordedTradedSecond> seconds, CancellationToken cancellationToken)
        {
            Written.Add(path);
            return Task.CompletedTask;
        }

        public Task WriteOptionSamplesAsync(MarketArchivePath path, IReadOnlyList<RecordedOptionQuote> samples, CancellationToken cancellationToken)
        {
            Written.Add(path);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Each_underlying_recorded_on_each_finished_day_is_archived_oldest_day_first_and_today_never()
    {
        var history = new History(
            new RecordedSpotTick("ETH", "kraken", 3_000m, Now.AddDays(-2)),
            new RecordedSpotTick("BTC", "kraken", 90_000m, Now.AddDays(-1)),
            new RecordedSpotTick("ETH", "kraken", 3_010m, Now.AddDays(-1)),
            new RecordedSpotTick("BTC", "kraken", 90_100m, Now),
            new RecordedSpotTick("SOL", "kraken", 200m, Now.AddDays(-4)));
        var archive = new Archive();
        var clock = new FixedClock(Now);

        var outcomes = await new ArchiveFinishedMarketDays(history, new ExportMarketDay(history, archive, clock), clock).ArchiveAsync(3, TestContext.Current.CancellationToken);

        outcomes.Select(outcome => outcome.Path.RelativePath).ShouldBe(
        [
            "kind=spot-ticks/underlying=ETH/day=2026-12-21/part.parquet",
            "kind=option-samples/underlying=ETH/day=2026-12-21/part.parquet",
            "kind=traded-volume/underlying=ETH/day=2026-12-21/part.parquet",
            "kind=spot-ticks/underlying=BTC/day=2026-12-22/part.parquet",
            "kind=option-samples/underlying=BTC/day=2026-12-22/part.parquet",
            "kind=traded-volume/underlying=BTC/day=2026-12-22/part.parquet",
            "kind=spot-ticks/underlying=ETH/day=2026-12-22/part.parquet",
            "kind=option-samples/underlying=ETH/day=2026-12-22/part.parquet",
            "kind=traded-volume/underlying=ETH/day=2026-12-22/part.parquet",
        ]);
        outcomes.ShouldAllBe(outcome => outcome.Outcome == DayExport.Exported);
        outcomes[0].Rows.ShouldBe(1);
        history.DaysAsked.ShouldBe(
        [
            (new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero)),
            (new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero)),
            (new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero)),
        ]);
    }

    [Fact]
    public async Task A_second_run_finds_every_day_already_archived()
    {
        var history = new History(new RecordedSpotTick("BTC", "kraken", 90_000m, Now.AddDays(-1)));
        var archive = new Archive();
        var clock = new FixedClock(Now);
        var archiving = new ArchiveFinishedMarketDays(history, new ExportMarketDay(history, archive, clock), clock);
        await archiving.ArchiveAsync(1, TestContext.Current.CancellationToken);

        var again = await archiving.ArchiveAsync(1, TestContext.Current.CancellationToken);

        again.Select(outcome => outcome.Outcome).ShouldAllBe(outcome => outcome == DayExport.AlreadyArchived);
        archive.Written.Count.ShouldBe(Enum.GetValues<ArchivedKind>().Length);
        again.Count.ShouldBe(archive.Written.Count);
    }
}
