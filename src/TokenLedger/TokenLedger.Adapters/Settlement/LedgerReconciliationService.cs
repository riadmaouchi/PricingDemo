using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed partial class LedgerReconciliationService(IServiceScopeFactory scopeFactory, TokenLedgerMetrics metrics, TimeProvider timeProvider, ILogger<LedgerReconciliationService> logger) : BackgroundService
{
    public static readonly TimeSpan ReconciliationInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(ReconciliationInterval, timeProvider);
        do
        {
            await ReconcileAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var gaps = await scope.ServiceProvider.GetRequiredService<ReconcileWithTheBook>().FindGapsAsync(cancellationToken);
            metrics.RecordReconciliation(gaps);
            foreach (var gap in gaps)
            {
                LogGap(gap.Kind, gap.TradeId, gap.InTheBook, gap.InTheLedger);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReconciliationDeferred(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Kind}: trade {TradeId}, {InTheBook} in the positions, {InTheLedger} in the token ledger")]
    private partial void LogGap(LedgerGapKind kind, Guid tradeId, DeskTrade? inTheBook, DeskTrade? inTheLedger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The token ledger is compared with the positions at the next round")]
    private partial void LogReconciliationDeferred(Exception exception);
}
