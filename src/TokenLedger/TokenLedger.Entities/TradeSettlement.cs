namespace TokenLedger.Entities;

public sealed record DeliveredOption(Guid OptionId, string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, string Right)
{
    public const string Call = "Call";

    public decimal IntrinsicValueAt(decimal deliveryPrice) =>
        Math.Max(Right == Call ? deliveryPrice - Strike : Strike - deliveryPrice, 0m);
}

public sealed record TradeSettlement(
    Guid TradeId,
    string Buyer,
    string Seller,
    DeliveredOption Option,
    decimal Quantity,
    decimal Premium,
    DateTimeOffset TradedAt,
    DateTimeOffset? SettledAt = null)
{
    public const string DeskAccount = "desk";
    public const string RequestedBy = "settlement";

    public bool IsSettled => SettledAt is not null;

    public bool IsDeliveredFree => Premium == 0m;

    public static TradeSettlement WithTheDesk(Guid tradeId, string client, bool isBoughtByTheClient, DeliveredOption option, decimal quantity, decimal dollarsPerUnit, DateTimeOffset tradedAt) =>
        new(
            tradeId,
            isBoughtByTheClient ? client : DeskAccount,
            isBoughtByTheClient ? DeskAccount : client,
            option,
            quantity,
            PremiumOf(quantity, dollarsPerUnit),
            tradedAt);

    public static decimal PremiumOf(decimal quantity, decimal dollarsPerUnit) => decimal.Round(quantity * dollarsPerUnit, TokenMovement.Decimals);

    public TokenMovement PaymentAt(DateTimeOffset now) =>
        TokenMovement.Transfer(TradeId, Buyer, Seller, Premium, new MovementOrigin(RequestedBy, now, $"premium {Option.OptionId}"));
}

public sealed record OptionHolding(string AccountId, DeliveredOption Option, decimal Quantity);
