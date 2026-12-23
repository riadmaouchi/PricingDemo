using MessagePack;

namespace MarketData.Contracts;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record VenueTradedSecond(
    string UnderlyingSymbol,
    string Venue,
    DateTimeOffset StartsAt,
    double Volume,
    double Low,
    double High,
    double VolumeWeightedPrice,
    int TradeCount);
