namespace TokenLedger.Adapters.Persistence;

public sealed class TokenAccountRecord
{
    public string AccountId { get; set; } = string.Empty;

    public decimal Balance { get; set; }

    public decimal DollarsAwaitingIssuance { get; set; }

    public decimal Pledged { get; set; }

    public string? FreezeReason { get; set; }

    public string? FrozenBy { get; set; }

    public string? FrozenBySubject { get; set; }

    public DateTimeOffset? FrozenAt { get; set; }
}

public sealed class IssuanceRequestRecord
{
    public Guid MovementId { get; set; }

    public string AccountId { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string RequestedBy { get; set; } = string.Empty;

    public string RequestedBySubject { get; set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; set; }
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

    public string? ApprovedBy { get; set; }

    public string? Network { get; set; }

    public string? NetworkTransaction { get; set; }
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

public sealed class MarginCallRecord
{
    public long CallId { get; set; }

    public string AccountId { get; set; } = string.Empty;

    public decimal TokensMissing { get; set; }

    public DateTimeOffset CalledAt { get; set; }

    public DateTimeOffset? MetAt { get; set; }
}
