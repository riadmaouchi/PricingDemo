using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Quoting.UseCases;
using StackExchange.Redis;

namespace Quoting.Adapters.Studies;

public static class QuotingRulesStudiesHostBuilderExtensions
{
    public const string DeskState = "desk-state";

    public static void AddQuotingRulesStudies(this IHostApplicationBuilder builder)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(DeskState)))
        {
            return;
        }

        builder.AddKeyedRedisClient(DeskState);
        builder.Services.AddSingleton<IQuotingRulesStudies>(services => new ValkeyQuotingRulesStudies(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskState)));
        builder.Services.AddTransient<StudyQuotingRules>();
        builder.Services.AddHostedService<QuotingRulesStudyService>();
    }
}
