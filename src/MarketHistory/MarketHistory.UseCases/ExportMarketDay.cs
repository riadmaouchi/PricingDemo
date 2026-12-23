using MarketHistory.Entities;

namespace MarketHistory.UseCases;

public interface IMarketArchive
{
    Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken);

    Task WriteSpotTicksAsync(MarketArchivePath path, IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken);

    Task WriteOptionSamplesAsync(MarketArchivePath path, IReadOnlyList<RecordedOptionQuote> samples, CancellationToken cancellationToken);

    Task WriteTradedSecondsAsync(MarketArchivePath path, IReadOnlyList<RecordedTradedSecond> seconds, CancellationToken cancellationToken);
}

public enum DayExport
{
    Exported,
    AlreadyArchived,
    NotFinished,
}

public sealed record DayExportOutcome(DayExport Outcome, MarketArchivePath Path, int Rows);

public sealed class ExportMarketDay(IMarketHistory history, IMarketArchive archive, TimeProvider timeProvider)
{
    public Task<DayExportOutcome> ExportAsync(ArchivedKind kind, string underlyingSymbol, DateOnly day, CancellationToken cancellationToken) => kind switch
    {
        ArchivedKind.SpotTicks => ExportSpotTicksAsync(underlyingSymbol, day, cancellationToken),
        ArchivedKind.OptionSamples => ExportOptionSamplesAsync(underlyingSymbol, day, cancellationToken),
        ArchivedKind.TradedVolume => ExportTradedSecondsAsync(underlyingSymbol, day, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of market data is not exported."),
    };

    public Task<DayExportOutcome> ExportTradedSecondsAsync(string underlyingSymbol, DateOnly day, CancellationToken cancellationToken) =>
        ExportAsync(
            MarketArchivePath.Of(ArchivedKind.TradedVolume, underlyingSymbol, day),
            path => history.TradedSecondsAsync(path.UnderlyingSymbol, path.StartsAt, path.EndsBefore, cancellationToken),
            (path, seconds) => archive.WriteTradedSecondsAsync(path, seconds, cancellationToken),
            cancellationToken);

    public Task<DayExportOutcome> ExportSpotTicksAsync(string underlyingSymbol, DateOnly day, CancellationToken cancellationToken) =>
        ExportAsync(
            MarketArchivePath.Of(ArchivedKind.SpotTicks, underlyingSymbol, day),
            path => history.SpotTicksAsync(path.UnderlyingSymbol, path.StartsAt, path.EndsBefore, cancellationToken),
            (path, ticks) => archive.WriteSpotTicksAsync(path, ticks, cancellationToken),
            cancellationToken);

    public Task<DayExportOutcome> ExportOptionSamplesAsync(string underlyingSymbol, DateOnly day, CancellationToken cancellationToken) =>
        ExportAsync(
            MarketArchivePath.Of(ArchivedKind.OptionSamples, underlyingSymbol, day),
            path => history.OptionSamplesAsync(path.UnderlyingSymbol, path.StartsAt, path.EndsBefore, cancellationToken),
            (path, samples) => archive.WriteOptionSamplesAsync(path, samples, cancellationToken),
            cancellationToken);

    private async Task<DayExportOutcome> ExportAsync<TRow>(
        MarketArchivePath path,
        Func<MarketArchivePath, Task<IReadOnlyList<TRow>>> read,
        Func<MarketArchivePath, IReadOnlyList<TRow>, Task> write,
        CancellationToken cancellationToken)
    {
        if (path.EndsBefore > timeProvider.GetUtcNow())
        {
            return new DayExportOutcome(DayExport.NotFinished, path, 0);
        }

        if (await archive.HoldsAsync(path, cancellationToken))
        {
            return new DayExportOutcome(DayExport.AlreadyArchived, path, 0);
        }

        var rows = await read(path);
        await write(path, rows);
        return new DayExportOutcome(DayExport.Exported, path, rows.Count);
    }
}
