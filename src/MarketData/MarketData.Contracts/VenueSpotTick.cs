using MessagePack;

namespace MarketData.Contracts;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record VenueSpotTick(string UnderlyingSymbol, string Venue, double Price, DateTimeOffset QuotedAt);
