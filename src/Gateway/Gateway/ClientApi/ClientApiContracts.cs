using System.Text.Json.Serialization;

namespace Gateway.ClientApi;

[JsonConverter(typeof(JsonStringEnumConverter<OptionRight>))]
public enum OptionRight
{
    Call,
    Put,
}

[JsonConverter(typeof(JsonStringEnumConverter<ClientSide>))]
public enum ClientSide
{
    Buy,
    Sell,
}

public sealed record TradableOption(Guid OptionId, string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, OptionRight Right);

public sealed record PackageLegTerms(TradableOption? Option, ClientSide? Side, int Ratio = 1);

public sealed record QuoteRequestTerms(TradableOption? Option, decimal Quantity, bool HedgesDelta = false, PackageLegTerms?[]? Legs = null);

public sealed record PackageLeg(TradableOption Option, ClientSide Side, int Ratio);

public sealed record ExecutablePrice(long Version, decimal? Bid, decimal? Ask, DateTimeOffset? ValidUntil);

public sealed record ClientTrade(string Side, decimal Price);

public sealed record ClientQuoteRequest(
    Guid RequestId,
    TradableOption Option,
    decimal Quantity,
    bool HedgesDelta,
    string Status,
    ExecutablePrice Price,
    DateTimeOffset ExpiresAt,
    ClientTrade? Trade,
    string? RejectionReason,
    PackageLeg[] Legs);

public sealed record PriceAcceptance(long PriceVersion, ClientSide? Side, decimal? Price, decimal? Quantity = null);

public sealed record AcceptanceAnswer(bool IsTraded, Guid? TradeId, decimal? Price, string? Refusal, decimal? AcceptableQuantity);

public sealed record ParentOrderRequest(TradableOption? Option, ClientSide? Side, decimal Quantity, decimal QuantityStep, int DurationInMinutes, decimal? LimitPrice = null);

public sealed record ParentOrderTrade(Guid RequestId, decimal Quantity, decimal Price, DateTimeOffset TradedAt);

public sealed record ClientParentOrder(
    Guid OrderId,
    TradableOption Option,
    ClientSide Side,
    decimal Quantity,
    decimal QuantityStep,
    decimal? LimitPrice,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string State,
    decimal QuantityDone,
    decimal? AveragePrice,
    ParentOrderTrade[] Trades);
