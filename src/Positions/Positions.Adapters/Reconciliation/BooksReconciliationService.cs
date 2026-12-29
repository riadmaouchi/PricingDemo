using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Positions.Entities;
using Positions.UseCases;

namespace Positions.Adapters.Reconciliation;

public sealed partial class BooksReconciliationService(IServiceScopeFactory scopeFactory, PositionsMetrics metrics, TimeProvider timeProvider, ILogger<BooksReconciliationService> logger) : BackgroundService
{
    public static readonly TimeSpan ReconciliationInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(ReconciliationInterval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var gaps = await scope.ServiceProvider.GetRequiredService<ReconcileTheBooks>().FindGapsAsync(stoppingToken);
                foreach (var gap in gaps)
                {
                    LogGap(gap.Kind, gap.OptionId, gap.RequestId, gap.ExpectedQuantity, gap.BookedQuantity);
                }

                metrics.RecordReconciliation(gaps);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogReconciliationDeferred(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Kind}: option {OptionId}, request {RequestId}, {ExpectedQuantity} expected, {BookedQuantity} in the book")]
    private partial void LogGap(BookGapKind kind, Guid optionId, Guid? requestId, decimal expectedQuantity, decimal bookedQuantity);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reconciliation of the books deferred to the next round")]
    private partial void LogReconciliationDeferred(Exception exception);
}
