using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed partial class MarginCallsService(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<MarginCallsService> logger) : BackgroundService
{
    public static readonly TimeSpan MeasureInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(MeasureInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var round = await scope.ServiceProvider.GetRequiredService<CallMargins>().CallAsync(stoppingToken);
                if (round != new MarginRound(0, 0, 0))
                {
                    LogRound(round.Called, round.Met, round.NotMeasured);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogRoundDeferred(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Margins measured: {Called} clients called, {Met} calls met, {NotMeasured} margins not measured")]
    private partial void LogRound(int called, int met, int notMeasured);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The margins are measured at the next round")]
    private partial void LogRoundDeferred(Exception exception);
}
