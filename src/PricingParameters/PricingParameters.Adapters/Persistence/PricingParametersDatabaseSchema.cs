using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace PricingParameters.Adapters.Persistence;

public static class PricingParametersDatabaseSchema
{
    public const string Name = "pricing_parameters";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public static void ConfigureNpgsql(NpgsqlDbContextOptionsBuilder npgsql) => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Name);
}
