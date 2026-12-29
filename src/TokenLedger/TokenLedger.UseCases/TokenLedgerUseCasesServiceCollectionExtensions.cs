using Microsoft.Extensions.DependencyInjection;

namespace TokenLedger.UseCases;

public static class TokenLedgerUseCasesServiceCollectionExtensions
{
    public static IServiceCollection AddTokenLedgerUseCases(this IServiceCollection services) =>
        services.AddScoped<MoveTokens>().AddScoped<BrowseTokenLedger>().AddScoped<SettleTrades>().AddScoped<BrowseSettlements>().AddScoped<ReadSettlementOpening>()
            .AddScoped<MeasureMargins>().AddScoped<CallMargins>().AddScoped<BrowseMarginCalls>().AddScoped<ReadAccountStatement>()
            .AddScoped<FreezeAccounts>().AddScoped<BrowseIssuanceRequests>().AddScoped<AuditTheNetwork>();
}
