using Microsoft.Extensions.DependencyInjection;

namespace RequestHistory.UseCases;

public static class RequestHistoryUseCasesServiceCollectionExtensions
{
    public static IServiceCollection AddRequestHistoryUseCases(this IServiceCollection services) =>
        services.AddScoped<ArchiveSettledRequest>().AddScoped<BrowseRequestHistory>().AddScoped<ExportDecisionAudit>().AddScoped<SummarizeClientMarkOuts>().AddScoped<SummarizeClientProfits>().AddScoped<ReadSettledRequests>().AddScoped<ArchiveDeskDecision>().AddScoped<ExportDeskDecisions>();
}
