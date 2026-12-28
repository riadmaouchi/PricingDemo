using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using TokenLedger.Adapters.Persistence;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters;

public static class TokenLedgerAdaptersHostBuilderExtensions
{
    public const string DatabaseConnectionName = "token-ledger-db";

    public static IHostApplicationBuilder AddTokenLedgerAdapters(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<TokenLedgerDbContext>(
            DatabaseConnectionName,
            configureDbContextOptions: options => options.UseNpgsql(TokenLedgerDatabaseSchema.ConfigureNpgsql));
        builder.Services.AddScoped<ITokenLedger, EntityFrameworkTokenLedger>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        return builder;
    }
}
