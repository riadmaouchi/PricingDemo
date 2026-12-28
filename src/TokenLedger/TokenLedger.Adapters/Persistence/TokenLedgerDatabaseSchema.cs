using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace TokenLedger.Adapters.Persistence;

public static class TokenLedgerDatabaseSchema
{
    public const string Name = "token_ledger";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Name);
}
