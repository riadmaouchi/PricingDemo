namespace MarketData.Adapters.Sources;

public sealed class DeribitPriceSourceOptions
{
    public static readonly string[] DefaultPriceIndexes = ["btc_usd", "eth_usd", "sol_usdc", "xrp_usdc", "avax_usdc", "trx_usdc"];

    public Uri WebSocketAddress { get; set; } = new("wss://www.deribit.com/ws/api/v2");

    public string[] PriceIndexes { get; set; } = [];

    public TimeSpan ReconnectionDelay { get; set; } = TimeSpan.FromSeconds(2);

    public IReadOnlyList<string> EffectivePriceIndexes => PriceIndexes.Length > 0 ? PriceIndexes : DefaultPriceIndexes;
}
