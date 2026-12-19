namespace MarketData.UseCases;

public interface IRelayedUnderlyings
{
    long Version { get; }

    IReadOnlyList<string> CurrentOptionUnderlyings();

    IReadOnlyList<string> CurrentSpotUnderlyings();

    bool RelaysChain(string underlyingSymbol, DateOnly expiryDate);

    Task ChangedAfter(long version);
}
