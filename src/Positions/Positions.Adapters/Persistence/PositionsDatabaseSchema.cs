using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Positions.Adapters.Persistence;

public static class PositionsDatabaseSchema
{
    public const string Name = "positions";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Name);
}
