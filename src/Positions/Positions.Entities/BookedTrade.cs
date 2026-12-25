namespace Positions.Entities;

public enum OptionRight
{
    Call,
    Put,
}

public enum DeskSide
{
    Buy,
    Sell,
}

public sealed record PositionedOption(Guid OptionId, string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, OptionRight Right, decimal ContractMultiplier = 1m);

public sealed record TradeOrigin(Guid RequestId, string ClientId, long QuoteVersion);

public sealed record BookedTrade(Guid TradeId, PositionedOption Option, DeskSide DeskSide, decimal Quantity, decimal Price, DateTimeOffset ExecutedAt, TradeOrigin Origin)
{
    public decimal SignedQuantity => DeskSide == DeskSide.Buy ? Quantity : -Quantity;

    public static DeskSide DeskSideOpposite(string clientSide)
    {
        if (string.Equals(clientSide, "Buy", StringComparison.OrdinalIgnoreCase))
        {
            return DeskSide.Sell;
        }

        return string.Equals(clientSide, "Sell", StringComparison.OrdinalIgnoreCase)
            ? DeskSide.Buy
            : throw new ArgumentException($"Client side {clientSide} is neither Buy nor Sell.", nameof(clientSide));
    }
}
