using MarketHistory.Entities;
using MarketHistory.UseCases;

namespace MarketHistory.Tests;

public sealed class ExportMarketDayTests
{
    private static readonly DateOnly Day = new(2026, 12, 21);
    private static readonly DateTimeOffset Midnight = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class History(params RecordedSpotTick[] ticks) : IMarketHistory
    {
        public List<RecordedOptionQuote> Samples { get; } = [];

        public List<(string Underlying, DateTimeOffset From, DateTimeOffset Before)> Reads { get; } = [];

        public Task<IReadOnlyList<RecordedSpotTick>> SpotTicksAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
        {
            Reads.Add((underlyingSymbol, from, before));
            return Task.FromResult<IReadOnlyList<RecordedSpotTick>>([.. ticks.Where(tick => tick.UnderlyingSymbol == underlyingSymbol && tick.QuotedAt >= from && tick.QuotedAt < before)]);
        }

        public Task<IReadOnlyList<RecordedOptionQuote>> OptionSamplesAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RecordedOptionQuote>>([.. Samples.Where(sample => sample.UnderlyingSymbol == underlyingSymbol && sample.SampledAt >= from && sample.SampledAt < before)]);

        public Task<IReadOnlyList<string>> UnderlyingsRecordedAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([.. ticks.Where(tick => tick.QuotedAt >= from && tick.QuotedAt < before).Select(tick => tick.UnderlyingSymbol).Distinct().Order(StringComparer.Ordinal)]);
    }

    private sealed class Archive : IMarketArchive
    {
        public Dictionary<MarketArchivePath, IReadOnlyList<RecordedSpotTick>> Files { get; } = [];

        public Dictionary<MarketArchivePath, IReadOnlyList<RecordedOptionQuote>> OptionFiles { get; } = [];

        public Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken) => Task.FromResult(Files.ContainsKey(path) || OptionFiles.ContainsKey(path));

        public Task WriteOptionSamplesAsync(MarketArchivePath path, IReadOnlyList<RecordedOptionQuote> samples, CancellationToken cancellationToken)
        {
            OptionFiles[path] = samples;
            return Task.CompletedTask;
        }

        public Task WriteSpotTicksAsync(MarketArchivePath path, IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken)
        {
            Files[path] = ticks;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_finished_day_is_exported_once_with_its_own_ticks_only()
    {
        var history = new History(
            new RecordedSpotTick("BTC", "kraken", 100m, Midnight.AddTicks(-1)),
            new RecordedSpotTick("BTC", "kraken", 101m, Midnight),
            new RecordedSpotTick("BTC", "coinbase", 102m, Midnight.AddDays(1).AddTicks(-1)),
            new RecordedSpotTick("BTC", "kraken", 103m, Midnight.AddDays(1)),
            new RecordedSpotTick("ETH", "kraken", 3_000m, Midnight.AddHours(1)));
        var archive = new Archive();
        var export = new ExportMarketDay(history, archive, new FixedClock(Midnight.AddDays(1)));

        var first = await export.ExportSpotTicksAsync(" btc ", Day, TestContext.Current.CancellationToken);
        var again = await export.ExportSpotTicksAsync("BTC", Day, TestContext.Current.CancellationToken);

        (first.Outcome, first.Rows, first.Path.RelativePath).ShouldBe((DayExport.Exported, 2, "kind=spot-ticks/underlying=BTC/day=2026-12-21/part.parquet"));
        archive.Files.ShouldHaveSingleItem().Value.Select(tick => tick.Price).ShouldBe([101m, 102m]);
        history.Reads.ShouldHaveSingleItem().ShouldBe(("BTC", Midnight, Midnight.AddDays(1)));
        (again.Outcome, again.Rows).ShouldBe((DayExport.AlreadyArchived, 0));
    }

    [Fact]
    public async Task A_day_not_finished_yet_is_not_exported_and_a_quiet_day_is_archived_empty()
    {
        var archive = new Archive();

        (await new ExportMarketDay(new History(), archive, new FixedClock(Midnight.AddDays(1).AddTicks(-1))).ExportSpotTicksAsync("BTC", Day, TestContext.Current.CancellationToken))
            .Outcome.ShouldBe(DayExport.NotFinished);
        archive.Files.ShouldBeEmpty();

        var quiet = await new ExportMarketDay(new History(), archive, new FixedClock(Midnight.AddDays(1))).ExportSpotTicksAsync("BTC", Day, TestContext.Current.CancellationToken);

        (quiet.Outcome, quiet.Rows).ShouldBe((DayExport.Exported, 0));
        archive.Files.ShouldHaveSingleItem().Value.ShouldBeEmpty();
    }

    [Fact]
    public void An_archived_file_is_named_by_its_kind_underlying_and_day()
    {
        MarketArchivePath.Of(ArchivedKind.OptionSamples, " eth ", Day).RelativePath.ShouldBe("kind=option-samples/underlying=ETH/day=2026-12-21/part.parquet");
        var path = MarketArchivePath.Of(ArchivedKind.SpotTicks, "BTC", Day);
        (path.StartsAt, path.EndsBefore).ShouldBe((Midnight, Midnight.AddDays(1)));
    }

    [Fact]
    public async Task A_finished_day_of_option_samples_is_exported_once_beside_the_spot_ticks_of_that_day()
    {
        var history = new History(new RecordedSpotTick("BTC", "kraken", 101m, Midnight));
        RecordedOptionQuote SampleAt(DateTimeOffset at) => new("BTC", new DateOnly(2026, 12, 25), "deribit", "BTC-25DEC26-100000-C", 100_000m, "Call", 0.05m, 0.06m, 0.055m, 0.6, at);
        history.Samples.AddRange([SampleAt(Midnight.AddTicks(-1)), SampleAt(Midnight), SampleAt(Midnight.AddDays(1).AddTicks(-1)), SampleAt(Midnight.AddDays(1))]);
        var archive = new Archive();
        var export = new ExportMarketDay(history, archive, new FixedClock(Midnight.AddDays(1)));

        var options = await export.ExportOptionSamplesAsync("btc", Day, TestContext.Current.CancellationToken);
        var spot = await export.ExportSpotTicksAsync("btc", Day, TestContext.Current.CancellationToken);
        var again = await export.ExportOptionSamplesAsync("BTC", Day, TestContext.Current.CancellationToken);

        (options.Outcome, options.Rows, options.Path.RelativePath).ShouldBe((DayExport.Exported, 2, "kind=option-samples/underlying=BTC/day=2026-12-21/part.parquet"));
        archive.OptionFiles.ShouldHaveSingleItem().Value.Select(sample => sample.SampledAt).ShouldBe([Midnight, Midnight.AddDays(1).AddTicks(-1)]);
        (spot.Outcome, spot.Rows).ShouldBe((DayExport.Exported, 1));
        again.Outcome.ShouldBe(DayExport.AlreadyArchived);
        (await new ExportMarketDay(history, archive, new FixedClock(Midnight)).ExportOptionSamplesAsync("ETH", Day, TestContext.Current.CancellationToken)).Outcome.ShouldBe(DayExport.NotFinished);
    }
}
