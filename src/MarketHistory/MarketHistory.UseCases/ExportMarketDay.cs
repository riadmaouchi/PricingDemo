using MarketHistory.Entities;

namespace MarketHistory.UseCases;

public interface IMarketArchive
{
    Task<bool> HoldsAsync(MarketArchivePath path, CancellationToken cancellationToken);

    Task WriteSpotTicksAsync(MarketArchivePath path, IReadOnlyList<RecordedSpotTick> ticks, CancellationToken cancellationToken);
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
    public async Task<DayExportOutcome> ExportSpotTicksAsync(string underlyingSymbol, DateOnly day, CancellationToken cancellationToken)
    {
        var path = MarketArchivePath.Of(ArchivedKind.SpotTicks, underlyingSymbol, day);
        if (path.EndsBefore > timeProvider.GetUtcNow())
        {
            return new DayExportOutcome(DayExport.NotFinished, path, 0);
        }

        if (await archive.HoldsAsync(path, cancellationToken))
        {
            return new DayExportOutcome(DayExport.AlreadyArchived, path, 0);
        }

        var ticks = await history.SpotTicksAsync(path.UnderlyingSymbol, path.StartsAt, path.EndsBefore, cancellationToken);
        await archive.WriteSpotTicksAsync(path, ticks, cancellationToken);
        return new DayExportOutcome(DayExport.Exported, path, ticks.Count);
    }
}
