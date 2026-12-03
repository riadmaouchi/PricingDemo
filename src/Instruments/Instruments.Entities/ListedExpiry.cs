namespace Instruments.Entities;

public readonly record struct ListedExpiry(string UnderlyingSymbol, DateOnly ExpiryDate, int ListedContracts);
