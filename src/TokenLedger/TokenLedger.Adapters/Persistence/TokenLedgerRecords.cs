namespace TokenLedger.Adapters.Persistence;

public sealed class TokenAccountRecord
{
    public string AccountId { get; set; } = string.Empty;

    public decimal Balance { get; set; }

    public decimal DollarsAwaitingIssuance { get; set; }
}

public sealed class TokenReserveRecord
{
    public const int OnlyReserveId = 1;

    public int ReserveId { get; set; }

    public decimal Dollars { get; set; }

    public decimal TokensInCirculation { get; set; }
}

public sealed class TokenMovementRecord
{
    public Guid MovementId { get; set; }

    public long Sequence { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string? FromAccount { get; set; }

    public string? ToAccount { get; set; }

    public decimal Amount { get; set; }

    public string RequestedBy { get; set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; set; }

    public string? Reference { get; set; }
}

public sealed class TradeSettlementRecord
{
    public Guid TradeId { get; set; }

    public string Buyer { get; set; } = string.Empty;

    public string Seller { get; set; } = string.Empty;

    public Guid OptionId { get; set; }

    public string UnderlyingSymbol { get; set; } = string.Empty;

    public DateOnly ExpiryDate { get; set; }

    public decimal Strike { get; set; }

    public string OptionRight { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    public decimal Premium { get; set; }

    public DateTimeOffset TradedAt { get; set; }

    public DateTimeOffset? SettledAt { get; set; }
}

public sealed class OptionHoldingRecord
{
    public string AccountId { get; set; } = string.Empty;

    public Guid OptionId { get; set; }

    public string UnderlyingSymbol { get; set; } = string.Empty;

    public DateOnly ExpiryDate { get; set; }

    public decimal Strike { get; set; }

    public string OptionRight { get; set; } = string.Empty;

    public decimal Quantity { get; set; }
}

public sealed class DeliveryPriceRecord
{
    public string UnderlyingSymbol { get; set; } = string.Empty;

    public DateOnly ExpiryDate { get; set; }

    public decimal Price { get; set; }
}
