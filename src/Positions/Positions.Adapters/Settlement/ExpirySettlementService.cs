using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Positions.UseCases;

namespace Positions.Adapters.Settlement;

public sealed partial class ExpirySettlementService(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<ExpirySettlementService> logger) : BackgroundService
{
    public static readonly TimeSpan SettlementInterval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SettlementInterval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var settled = await scope.ServiceProvider.GetRequiredService<SettleExpiredPositions>().SettleAsync(stoppingToken);
                if (settled > 0)
                {
                    LogSettled(settled);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogSettlementDeferred(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Settled} expired positions settled at their delivery price")]
    private partial void LogSettled(int settled);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settlement of expired positions deferred to the next round")]
    private partial void LogSettlementDeferred(Exception exception);
}
