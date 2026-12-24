using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace MarketNews.Adapters.Persistence;

public static class MarketNewsDatabaseSchema
{
    public const string Name = "market_news";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Name);
}
