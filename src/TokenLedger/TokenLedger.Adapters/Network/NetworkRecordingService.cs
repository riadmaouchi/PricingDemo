using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Network;

public sealed partial class NetworkRecordingService(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<NetworkRecordingService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var recorded = await scope.ServiceProvider.GetRequiredService<RecordOnTheNetwork>().RecordWhatWaitsAsync(stoppingToken);
                if (recorded > 0)
                {
                    LogRecorded(recorded);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogRecordingDeferred(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Recorded} movements are recorded on the test network")]
    private partial void LogRecorded(int recorded);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The movements wait for the test network and are sent again at the next round")]
    private partial void LogRecordingDeferred(Exception exception);
}
