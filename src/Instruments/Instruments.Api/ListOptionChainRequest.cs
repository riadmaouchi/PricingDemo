namespace Instruments.Api;

public sealed record ListOptionChainRequest(string UnderlyingSymbol, DateOnly ExpiryDate, IReadOnlyList<decimal> Strikes);
