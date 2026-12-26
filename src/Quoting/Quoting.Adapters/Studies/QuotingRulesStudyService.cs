using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Quoting.UseCases;

namespace Quoting.Adapters.Studies;

public sealed partial class QuotingRulesStudyService(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<QuotingRulesStudyService> logger) : BackgroundService
{
    public static readonly TimeSpan RoundInterval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RoundInterval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var studied = await scope.ServiceProvider.GetRequiredService<StudyQuotingRules>().AdvanceAsync(stoppingToken);
                if (studied > 0)
                {
                    LogStudied(studied);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogStudyDeferred(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Studied} recorded days studied under the pricing rules asked")]
    private partial void LogStudied(int studied);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Study of the pricing rules deferred to the next round")]
    private partial void LogStudyDeferred(Exception exception);
}
