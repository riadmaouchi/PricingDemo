using System.Diagnostics;
using Positions.Entities;

namespace Positions.UseCases;

public enum BookingOutcome
{
    Booked,
    AlreadyBooked,
}

public sealed class BookExecutedTrade(IPositionBook book)
{
    public const int MaximumAttempts = 3;

    public async Task<BookingOutcome> BookAsync(BookedTrade trade, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            if (await book.HasBookedAsync(trade.TradeId, cancellationToken))
            {
                return BookingOutcome.AlreadyBooked;
            }

            var position = await book.FindAsync(trade.Option.OptionId, cancellationToken) ?? new OptionPosition(trade.Option);
            position.Book(trade);
            try
            {
                await book.SaveAsync(position, trade, cancellationToken);
                return BookingOutcome.Booked;
            }
            catch (TradeAlreadyBookedException)
            {
                return BookingOutcome.AlreadyBooked;
            }
            catch (ConcurrentBookingException) when (attempt < MaximumAttempts)
            {
                continue;
            }
        }

        throw new UnreachableException("The last attempt either books the trade or lets its concurrency conflict through.");
    }
}

public sealed class BrowsePositions(IPositionBook book)
{
    public Task<IReadOnlyList<OptionPosition>> ListAsync(string? underlyingSymbol, CancellationToken cancellationToken) =>
        book.ListAsync(string.IsNullOrWhiteSpace(underlyingSymbol) ? null : underlyingSymbol.Trim().ToUpperInvariant(), cancellationToken);
}
