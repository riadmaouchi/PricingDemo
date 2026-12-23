using Microsoft.EntityFrameworkCore;

namespace MarketHistory.Adapters.Persistence;

public sealed class MarketHistoryRetentionOptions
{
    public const string SectionName = "MarketHistory";

    public int RetentionInDays { get; set; } = 400;
}

public static class MarketHistoryRetention
{
    public static readonly IReadOnlyList<string> RecordedTables = [MarketHistoryDatabaseSchema.SpotTicks, MarketHistoryDatabaseSchema.OptionQuotes, MarketHistoryDatabaseSchema.TradedSeconds];

    public static async Task KeepDaysAsync(MarketHistoryDbContext context, int days, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        foreach (var table in RecordedTables)
        {
            var hypertable = $"{MarketHistoryDatabaseSchema.Name}.{table}";
            await context.Database.ExecuteSqlAsync($"SELECT remove_retention_policy({hypertable}::regclass, if_exists => true)", cancellationToken);
            await context.Database.ExecuteSqlAsync($"SELECT add_retention_policy({hypertable}::regclass, drop_after => make_interval(days => {days}))", cancellationToken);
        }
    }
}
