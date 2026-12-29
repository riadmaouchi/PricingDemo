namespace Quoting.Adapters.OrderBooks;

public sealed class HedgeOrderBooksOptions
{
    public const string ConfigurationSectionName = "Quoting:HedgeOrderBooks";

    public bool Enabled { get; set; }

    public bool Simulated { get; set; }

    public string? RefusingVenue { get; set; }

    public TimeSpan ReadTimeout { get; set; } = TimeSpan.FromSeconds(2);

    public Dictionary<string, decimal> TakerFees { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [PublicOrderBook.Kraken.Venue] = 0.008m,
        [PublicOrderBook.Coinbase.Venue] = 0.006m,
        [PublicOrderBook.Bitstamp.Venue] = 0.004m,
        [PublicOrderBook.Okx.Venue] = 0.001m,
        [PublicOrderBook.Binance.Venue] = 0.001m,
        [PublicOrderBook.Bybit.Venue] = 0.001m,
    };

    public Dictionary<string, decimal> MakerFees { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [PublicOrderBook.Kraken.Venue] = 0.004m,
        [PublicOrderBook.Coinbase.Venue] = 0.004m,
        [PublicOrderBook.Bitstamp.Venue] = 0.003m,
        [PublicOrderBook.Okx.Venue] = 0.0008m,
        [PublicOrderBook.Binance.Venue] = 0.001m,
        [PublicOrderBook.Bybit.Venue] = 0.001m,
    };

    public bool NeverMixesRealAndSimulatedBooks => !(Enabled && Simulated);

    public bool RefusesOnlyWhenSimulated => string.IsNullOrEmpty(RefusingVenue) || (Simulated && TakerFees.ContainsKey(RefusingVenue));

    public bool AreFeesValid => AreValid(TakerFees) && AreValid(MakerFees);

    private static bool AreValid(Dictionary<string, decimal> fees) =>
        fees.All(fee => fee.Value is >= 0m and < 0.1m && PublicOrderBook.All.Any(book => string.Equals(book.Venue, fee.Key, StringComparison.OrdinalIgnoreCase)));
}
