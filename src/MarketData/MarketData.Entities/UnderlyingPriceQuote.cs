namespace MarketData.Entities;

public readonly record struct UnderlyingPriceQuote(string UnderlyingSymbol, double Price, DateTimeOffset QuotedAt, string Source, int ContributorCount = 1, double? TradedQuantity = null, bool IsTradeOnly = false);
