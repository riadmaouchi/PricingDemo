namespace MarketData.UseCases;

public interface IRelayedUnderlyings
{
    long Version { get; }

    IReadOnlyList<string> OptionUnderlyings { get; }

    IReadOnlyList<string> SpotUnderlyings { get; }

    bool RelaysChain(string underlyingSymbol, DateOnly expiryDate);

    Task ChangedAfter(long version);
}
