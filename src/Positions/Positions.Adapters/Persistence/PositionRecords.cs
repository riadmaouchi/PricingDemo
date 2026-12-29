namespace Positions.Adapters.Persistence;

public sealed class OptionPositionRecord
{
    public Guid OptionId { get; set; }

    public string UnderlyingSymbol { get; set; } = string.Empty;

    public DateOnly ExpiryDate { get; set; }

    public decimal Strike { get; set; }

    public string Right { get; set; } = string.Empty;

    public decimal NetQuantity { get; set; }

    public decimal AverageOpenPrice { get; set; }

    public decimal RealizedProfitAndLoss { get; set; }

    public int TradeCount { get; set; }

    public DateTimeOffset? LastTradedAt { get; set; }

    public long Version { get; set; }
}

public sealed class BookedTradeRecord
{
    public Guid TradeId { get; set; }

    public Guid OptionId { get; set; }

    public string DeskSide { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    public decimal Price { get; set; }

    public DateTimeOffset ExecutedAt { get; set; }

    public Guid? RequestId { get; set; }

    public string? ClientId { get; set; }

    public long? QuoteVersion { get; set; }
}

public sealed class SettledTradeLegRecord
{
    public Guid RequestId { get; set; }

    public Guid OptionId { get; set; }

    public decimal DeskQuantity { get; set; }

    public DateTimeOffset SettledAt { get; set; }
}
