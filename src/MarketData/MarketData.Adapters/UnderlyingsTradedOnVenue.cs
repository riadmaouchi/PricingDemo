using Instruments.Contracts.Products;
using MarketData.Adapters.Sources.Alpaca;
using MarketData.UseCases;

namespace MarketData.Adapters;

public sealed class UnderlyingsTradedOnVenue(IRelayedUnderlyings relayed, Func<string, bool> isTraded) : IRelayedUnderlyings
{
    public static UnderlyingsTradedOnVenue Crypto(IRelayedUnderlyings relayed) =>
        new(relayed, symbol => OptionProducts.Of(symbol) == OptionProducts.CryptoOption);

    public static UnderlyingsTradedOnVenue Alpaca(IRelayedUnderlyings relayed) =>
        new(relayed, symbol => AlpacaOptionChains.RootOf(symbol) is not null);

    public long Version => relayed.Version;

    public IReadOnlyList<string> CurrentOptionUnderlyings() => [.. relayed.CurrentOptionUnderlyings().Where(isTraded)];

    public IReadOnlyList<string> CurrentSpotUnderlyings() => [.. relayed.CurrentSpotUnderlyings().Where(isTraded)];

    public bool RelaysChain(string underlyingSymbol, DateOnly expiryDate) => isTraded(underlyingSymbol) && relayed.RelaysChain(underlyingSymbol, expiryDate);

    public Task ChangedAfter(long version) => relayed.ChangedAfter(version);
}
