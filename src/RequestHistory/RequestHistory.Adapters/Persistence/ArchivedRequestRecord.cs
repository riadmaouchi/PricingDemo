namespace RequestHistory.Adapters.Persistence;

public sealed class ArchivedRequestRecord
{
    public Guid RequestId { get; set; }

    public string ClientId { get; set; } = string.Empty;

    public string StrategyName { get; set; } = string.Empty;

    public string UnderlyingSymbol { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset SettledAt { get; set; }

    public string Outcome { get; set; } = string.Empty;

    public Guid? TradeId { get; set; }

    public string? TradeSide { get; set; }

    public decimal? TradePrice { get; set; }

    public decimal? ScreenMidAtTrade { get; set; }

    public decimal? DeskDollarDeltaPerPackage { get; set; }

    public decimal? LastBid { get; set; }

    public decimal? LastAsk { get; set; }

    public string? RejectionReason { get; set; }

    public string Legs { get; set; } = "[]";

    public string Decisions { get; set; } = "[]";

    public string MarkOuts { get; set; } = "[]";
}
