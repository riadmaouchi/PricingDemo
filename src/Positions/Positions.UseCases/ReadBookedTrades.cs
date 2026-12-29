namespace Positions.UseCases;

public sealed record ClientTradeBooked(Guid TradeId, string UnderlyingSymbol, decimal DeskQuantity, decimal Price);

public interface IBookedTrades
{
    IAsyncEnumerable<ClientTradeBooked> ListClientTradesAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);
}

public sealed class ReadBookedTrades(IBookedTrades bookedTrades)
{
    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    public static bool IsReadable(DateTimeOffset from, DateTimeOffset before) => from < before && before - from <= LongestPeriod;

    public IAsyncEnumerable<ClientTradeBooked> ReadAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        IsReadable(from, before)
            ? bookedTrades.ListClientTradesAsync(from, before, cancellationToken)
            : throw new ArgumentOutOfRangeException(nameof(before), before, $"Booked trades are read over at most {LongestPeriod.TotalDays} days.");
}
