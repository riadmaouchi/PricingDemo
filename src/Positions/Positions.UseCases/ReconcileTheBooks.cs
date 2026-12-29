using Positions.Entities;

namespace Positions.UseCases;

public sealed class ReconcileTheBooks(ISettledTrades settledTrades, IPositionBook book, IOptionExpirySchedule expirySchedule, TimeProvider timeProvider)
{
    public static readonly TimeSpan PeriodReconciled = TimeSpan.FromDays(7);
    public static readonly TimeSpan DeliveryGrace = TimeSpan.FromHours(1);
    public static readonly TimeSpan ExpirySettlementGrace = TimeSpan.FromDays(2);

    public async Task<IReadOnlyList<BookGap>> FindGapsAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var (from, before) = (now - PeriodReconciled, now - DeliveryGrace);
        var gaps = new List<BookGap>();
        gaps.AddRange((await settledTrades.ListSettledLegsAsync(from, before, cancellationToken)).Select(BookGap.Of).OfType<BookGap>());
        if (await settledTrades.FirstSettledAtAsync(cancellationToken) is { } firstSettledAt)
        {
            gaps.AddRange((await settledTrades.ListUnsettledBookingsAsync(from > firstSettledAt ? from : firstSettledAt, before, cancellationToken)).Select(BookGap.Of));
        }

        gaps.AddRange((await settledTrades.ListPositionsApartFromTheirTradesAsync(cancellationToken)).Select(BookGap.Of).OfType<BookGap>());
        gaps.AddRange((await book.ListAsync(null, cancellationToken))
            .Where(position => !position.IsFlat && now >= expirySchedule.ExpiresAt(position.Option.UnderlyingSymbol, position.Option.ExpiryDate) + ExpirySettlementGrace)
            .Select(BookGap.OfExpired));
        return gaps;
    }
}
