namespace Instruments.Entities;

public sealed record OptionChainKey(string UnderlyingSymbol, DateOnly ExpiryDate);
