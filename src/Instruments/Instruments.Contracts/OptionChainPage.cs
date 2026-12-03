namespace Instruments.Contracts;

public sealed record OptionChainPage(IReadOnlyList<OptionContractDescription> Contracts, string? NextPageAfterSymbol);
