using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace RequestHistory.Adapters.Persistence;

public static class RequestHistoryDatabaseSchema
{
    public const string Name = "request_history";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Name);
}
