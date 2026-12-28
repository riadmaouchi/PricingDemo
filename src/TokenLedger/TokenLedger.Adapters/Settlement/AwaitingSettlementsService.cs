using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed partial class AwaitingSettlementsService(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<AwaitingSettlementsService> logger) : BackgroundService
{
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RetryInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var settled = await scope.ServiceProvider.GetRequiredService<SettleTrades>().SettleWhatCanNowBePaidAsync(stoppingToken);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "{Settled} trades that waited for their payment are settled")]
    private partial void LogSettled(int settled);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The trades waiting for their payment are tried again at the next round")]
    private partial void LogSettlementDeferred(Exception exception);
}
