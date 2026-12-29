using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Grains;

public delegate Task<IReadOnlyList<DeskChainGreeks>> HoldingsOfTheDesk();

public sealed partial class DeskExposureReconciliation(
    IPositionsOfTheBook? book,
    HoldingsOfTheDesk holdings,
    IOptionExpirySchedule expirySchedule,
    QuotingMetrics metrics,
    TimeProvider timeProvider,
    ILogger<DeskExposureReconciliation> logger) : BackgroundService
{
    public static readonly TimeSpan ReconciliationInterval = TimeSpan.FromMinutes(10);

    private IReadOnlyList<HoldingGap> gapsOfTheLastRound = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (book is null)
        {
            return;
        }

        using var timer = new PeriodicTimer(ReconciliationInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await ReconcileAsync(book, stoppingToken);
        }
    }

    public async Task ReconcileAsync(IPositionsOfTheBook positions, CancellationToken cancellationToken)
    {
        try
        {
            var held = (await holdings()).Select(chain => new DeskHolding(chain.UnderlyingSymbol, chain.ExpiryDate, QuoteStreamMapping.ToHeldUnits(chain))).ToArray();
            var gaps = HoldingGap.Between(await positions.ListOpenAsync(cancellationToken), held, expirySchedule.ExpiresAt, timeProvider.GetUtcNow());
            var lasting = gaps.Where(gap => gap.WasAlreadyIn(gapsOfTheLastRound)).ToArray();
            gapsOfTheLastRound = gaps;
            metrics.RecordExposureReconciliation(lasting.Length);
            foreach (var gap in lasting)
            {
                LogGap(gap.UnderlyingSymbol, gap.ExpiryDate, gap.OptionId, gap.BookedUnits, gap.HeldUnits);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogReconciliationDeferred(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The limits of the desk count another quantity than its positions: {UnderlyingSymbol} {ExpiryDate}, option {OptionId}, {BookedUnits} units in the positions, {HeldUnits} in the exposure")]
    private partial void LogGap(string underlyingSymbol, DateOnly expiryDate, Guid optionId, decimal bookedUnits, decimal heldUnits);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The exposure of the desk is compared with its positions at the next round")]
    private partial void LogReconciliationDeferred(Exception exception);
}
