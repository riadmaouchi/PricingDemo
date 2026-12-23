using MarketHistory.Entities;

namespace MarketHistory.UseCases;

public sealed class ArchiveFinishedMarketDays(IMarketHistory history, ExportMarketDay export, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<DayExportOutcome>> ArchiveAsync(int daysToCatchUp, CancellationToken cancellationToken)
    {
        var outcomes = new List<DayExportOutcome>();
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        for (var daysAgo = daysToCatchUp; daysAgo >= 1; daysAgo--)
        {
            var day = today.AddDays(-daysAgo);
            var startsAt = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            foreach (var underlyingSymbol in await history.UnderlyingsRecordedAsync(startsAt, startsAt.AddDays(1), cancellationToken))
            {
                foreach (var kind in Enum.GetValues<ArchivedKind>())
                {
                    outcomes.Add(await export.ExportAsync(kind, underlyingSymbol, day, cancellationToken));
                }
            }
        }

        return outcomes;
    }
}
