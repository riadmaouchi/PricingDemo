using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed partial class ExpiredOptionsService(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<ExpiredOptionsService> logger) : BackgroundService
{
    public static readonly TimeSpan SettlementInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SettlementInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var settled = await scope.ServiceProvider.GetRequiredService<SettleExpiredOptions>().SettleAsync(stoppingToken);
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
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Settled} expired options are closed against the payment of their result")]
    private partial void LogSettled(int settled);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The expired options are settled at the next round")]
    private partial void LogSettlementDeferred(Exception exception);
}
