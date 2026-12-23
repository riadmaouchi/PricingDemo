using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace MarketHistory.Adapters.Persistence;

public static class MarketHistoryDatabaseSchema
{
    public const string Name = "market_history";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";
    public const string SpotTicks = "spot_ticks";
    public const string OptionQuotes = "option_quotes";
    public const string TradedSeconds = "traded_seconds";

    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Name);
}
