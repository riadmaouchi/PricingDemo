namespace MarketData.Adapters;

public sealed class MarketDataUnderlyingsOptions
{
    public static readonly string[] DefaultSymbols = ["BTC", "ETH", "SOL", "XRP", "DOGE", "BNB", "AVAX", "TRX", "HYPE"];
    public static readonly string[] DefaultSources = ["Deribit", "Binance", "Bybit", "Okx", "Coinbase", "Kraken", "Bitstamp"];

    public string[] Symbols { get; set; } = [];

    public IReadOnlyList<string> EffectiveSymbols => Symbols.Length > 0 ? Symbols : DefaultSymbols;
}
