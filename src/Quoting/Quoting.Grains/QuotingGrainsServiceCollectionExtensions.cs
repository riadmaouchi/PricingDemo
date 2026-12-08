using Microsoft.Extensions.DependencyInjection.Extensions;
using Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Quoting.Contracts;

namespace Quoting.Grains;

public static class QuotingGrainsServiceCollectionExtensions
{
    public static IServiceCollection AddQuotingGrainServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<QuotingGrainOptions>(configuration.GetSection(QuotingGrainOptions.ConfigurationSectionName));
        services.AddMessageContracts(QuotingMessagesJsonContext.Default);
        services.TryAddSingleton<IQuoteRequestJournalRetention, JournalsKeptForever>();
        return services;
    }
}
