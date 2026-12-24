using MarketNews.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketNews.Adapters.Persistence;

public static class SourceReadings
{
    public static Task KeepWithTheNewestReadingAsync(
        this MarketNewsDbContext context,
        SourceReading reading,
        Func<CancellationToken, Task> keep,
        CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            async token =>
            {
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(token);
                if (await context.IsTheNewestReadingAsync(reading, token))
                {
                    await keep(token);
                    await context.SaveChangesAsync(token);
                    await transaction.CommitAsync(token);
                }
            },
            cancellationToken);

    public static async Task<IReadOnlyList<SourceReading>> AllReadingsAsync(this MarketNewsDbContext context, CancellationToken cancellationToken) =>
        await context.SourceReadings.AsNoTracking().Select(reading => new SourceReading(reading.Source, reading.ReadAt)).ToListAsync(cancellationToken);

    private static async Task<bool> IsTheNewestReadingAsync(this MarketNewsDbContext context, SourceReading reading, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO market_news.source_readings AS kept (source, read_at) VALUES ({reading.Source}, {reading.ReadAt})
            ON CONFLICT (source) DO UPDATE SET read_at = excluded.read_at WHERE kept.read_at < excluded.read_at
            """,
            cancellationToken) == 1;
}
