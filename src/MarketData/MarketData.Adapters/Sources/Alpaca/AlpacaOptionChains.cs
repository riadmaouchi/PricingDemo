using System.Globalization;
using System.Text.Json;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.Alpaca;

public readonly record struct StrikeWindow(decimal Lowest, decimal Highest)
{
    public static StrikeWindow Around(decimal level, decimal range) => new(level * (1 - range), level * (1 + range));
}

public static class AlpacaOptionChains
{
    public const string VenueName = "alpaca";
    private const int StrikeDigits = 8;
    private const int ExpiryDigits = 6;
    private const decimal StrikeScale = 1_000m;

    private static readonly Dictionary<string, string> RootsSettledAtTheClose = new(StringComparer.OrdinalIgnoreCase) { ["SPX"] = "SPXW" };

    public static IReadOnlyCollection<string> Underlyings => RootsSettledAtTheClose.Keys;

    public static string? RootOf(string underlyingSymbol) => RootsSettledAtTheClose.GetValueOrDefault(underlyingSymbol);

    public static async Task<IReadOnlyList<OptionQuoteUpdate>> ReadAsync(HttpClient httpClient, string underlyingSymbol, DateOnly expiry, StrikeWindow? window, CancellationToken cancellationToken)
    {
        if (RootOf(underlyingSymbol) is not { } root)
        {
            return [];
        }

        var quotes = new List<OptionQuoteUpdate>();
        string? pageToken = null;
        do
        {
            using var response = await httpClient.GetAsync(AddressOf(root, expiry, window, pageToken), cancellationToken);
            response.EnsureSuccessStatusCode();
            using var page = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            quotes.AddRange(QuotesOf(page.RootElement, underlyingSymbol, root));
            pageToken = VenueOptionTickerParsing.Text(page.RootElement, "next_page_token");
        }
        while (!string.IsNullOrEmpty(pageToken));

        return quotes;
    }

    public static Uri AddressOf(string root, DateOnly expiry, StrikeWindow? window, string? pageToken)
    {
        var strikes = window is { } range
            ? string.Create(CultureInfo.InvariantCulture, $"&strike_price_gte={range.Lowest:0.##}&strike_price_lte={range.Highest:0.##}")
            : string.Empty;
        var page = string.IsNullOrEmpty(pageToken) ? string.Empty : $"&page_token={Uri.EscapeDataString(pageToken)}";
        return new Uri(string.Create(CultureInfo.InvariantCulture, $"v1beta1/options/snapshots/{root}?feed=indicative&limit=1000&expiration_date={expiry:yyyy-MM-dd}{strikes}{page}"), UriKind.Relative);
    }

    public static IEnumerable<OptionQuoteUpdate> QuotesOf(JsonElement page, string underlyingSymbol, string root)
    {
        if (!page.TryGetProperty("snapshots", out var snapshots) || snapshots.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        foreach (var snapshot in snapshots.EnumerateObject())
        {
            if (TermsOf(snapshot.Name, underlyingSymbol, root) is { } terms
                && snapshot.Value.TryGetProperty("latestQuote", out var quote)
                && quote.TryGetProperty("t", out var stamp)
                && stamp.TryGetDateTimeOffset(out var quotedAt))
            {
                yield return VenueOptionTickerParsing.Update(
                    VenueName,
                    snapshot.Name,
                    terms,
                    VenueOptionTickerParsing.PositiveDecimal(quote, "bp"),
                    VenueOptionTickerParsing.PositiveDecimal(quote, "ap"),
                    null,
                    null,
                    VenueOptionTickerParsing.PositiveDecimal(quote, "bs"),
                    VenueOptionTickerParsing.PositiveDecimal(quote, "as"),
                    quotedAt);
            }
        }
    }

    public static VenueOptionTerms? TermsOf(string contract, string underlyingSymbol, string root)
    {
        if (contract.Length != root.Length + ExpiryDigits + 1 + StrikeDigits || !contract.StartsWith(root, StringComparison.Ordinal))
        {
            return null;
        }

        var terms = contract[root.Length..];
        return VenueOptionTickerParsing.TermsOf(underlyingSymbol, terms[..ExpiryDigits], "yyMMdd", terms[^StrikeDigits..], terms.Substring(ExpiryDigits, 1)) is { } scaled
            ? scaled with { Strike = scaled.Strike / StrikeScale }
            : null;
    }
}
