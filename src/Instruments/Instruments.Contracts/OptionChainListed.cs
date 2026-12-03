namespace Instruments.Contracts;

public sealed record OptionChainListed(string UnderlyingSymbol, DateOnly ExpiryDate, int ContractCount, DateTimeOffset ListedAt);
