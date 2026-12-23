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
                outcomes.Add(await export.ExportSpotTicksAsync(underlyingSymbol, day, cancellationToken));
                outcomes.Add(await export.ExportOptionSamplesAsync(underlyingSymbol, day, cancellationToken));
            }
        }

        return outcomes;
    }
}
