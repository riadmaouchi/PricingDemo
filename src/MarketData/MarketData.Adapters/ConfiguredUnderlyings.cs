using MarketData.UseCases;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters;

public sealed class ConfiguredUnderlyings(IOptions<MarketDataUnderlyingsOptions> options) : IRelayedUnderlyings
{
    private static readonly Task Never = new TaskCompletionSource().Task;

    public long Version => 0;

    public IReadOnlyList<string> OptionUnderlyings => options.Value.EffectiveSymbols;

    public IReadOnlyList<string> SpotUnderlyings => options.Value.EffectiveSymbols;

    public bool RelaysChain(string underlyingSymbol, DateOnly expiryDate) => true;

    public Task ChangedAfter(long version) => Never;
}
