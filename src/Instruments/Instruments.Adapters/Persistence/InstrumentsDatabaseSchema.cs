using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Instruments.Adapters.Persistence;

public static class InstrumentsDatabaseSchema
{
    public const string Name = "instruments";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Name);
}
