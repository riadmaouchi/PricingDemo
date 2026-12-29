namespace Quoting.Entities;

public enum AcceptanceRejection
{
    NotStreaming,
    NoPriceOnThatSide,
    StaleQuote,
    QuoteExpired,
    MarketDataStale,
    QuantityNotOffered,
}

public readonly record struct Acceptance(Trade? Trade, AcceptanceRejection? Rejection)
{
    public static Acceptance Rejected(AcceptanceRejection rejection) => new(null, rejection);

    public bool IsAccepted => Trade is not null;
}
