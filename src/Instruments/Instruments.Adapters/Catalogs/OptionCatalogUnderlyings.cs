namespace Instruments.Adapters.Catalogs;

public sealed class OptionCatalogUnderlyings
{
    public static readonly string[] DefaultSymbols = ["BTC", "ETH", "SOL", "XRP", "DOGE", "BNB", "AVAX", "TRX", "HYPE"];

    public string[] Symbols { get; set; } = [];

    public IReadOnlyList<string> EffectiveSymbols => Symbols.Length > 0 ? Symbols : DefaultSymbols;
}
