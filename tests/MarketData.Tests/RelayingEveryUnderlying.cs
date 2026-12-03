using MarketData.UseCases;

namespace MarketData.Tests;

public sealed class RelayingEveryUnderlying(params string[] underlyings) : IRelayedUnderlyings
{
    public long Version => 0;

    public IReadOnlyList<string> OptionUnderlyings => underlyings;

    public IReadOnlyList<string> SpotUnderlyings => underlyings;

    public bool RelaysChain(string underlyingSymbol, DateOnly expiryDate) => true;

    public Task ChangedAfter(long version) => new TaskCompletionSource().Task;
}
