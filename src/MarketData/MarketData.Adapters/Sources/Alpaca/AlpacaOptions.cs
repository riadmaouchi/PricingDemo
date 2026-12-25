namespace MarketData.Adapters.Sources.Alpaca;

public sealed class AlpacaOptions
{
    public const string SectionName = "MarketData:Alpaca";

    public string? ApiKeyId { get; set; }

    public string? ApiSecretKey { get; set; }

    public Uri BaseAddress { get; set; } = new("https://data.alpaca.markets/");

    public TimeSpan IndexPollingInterval { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan OptionPollingInterval { get; set; } = TimeSpan.FromSeconds(15);

    public int WeeklyExpiries { get; set; } = 6;

    public decimal StrikeRange { get; set; } = 0.15m;

    public bool HasKey => !string.IsNullOrWhiteSpace(ApiKeyId) && !string.IsNullOrWhiteSpace(ApiSecretKey);
}
