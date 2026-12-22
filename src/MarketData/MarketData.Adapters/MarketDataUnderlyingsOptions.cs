namespace MarketData.Adapters;

public sealed class MarketDataUnderlyingsOptions
{
    public static readonly string[] DefaultSymbols = ["BTC", "ETH", "SOL", "XRP", "DOGE", "BNB", "AVAX", "TRX", "HYPE"];
    public static readonly string[] DefaultSources = ["Deribit", "Binance", "Bybit", "Okx", "Coinbase", "Kraken", "Bitstamp"];

    public string[] Symbols { get; set; } = [];

    public IReadOnlyList<string> EffectiveSymbols => Symbols.Length > 0 ? Symbols : DefaultSymbols;

    public static IReadOnlyList<string> SourcesToRun(IReadOnlyList<string>? configuredSources)
    {
        if (configuredSources is null || configuredSources.Count == 0)
        {
            return DefaultSources;
        }

        var simulated = nameof(UnderlyingPriceSourceKind.Simulated);
        return configuredSources.Any(source => string.Equals(source, simulated, StringComparison.OrdinalIgnoreCase)) ? [simulated] : configuredSources;
    }
}
