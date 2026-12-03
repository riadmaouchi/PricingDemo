using System.Text.Json;
namespace PricingParameters.Adapters.MarketSources;

public sealed class DeribitVolatilityIndexSource(HttpClient httpClient)
{
    public static readonly Uri BaseAddress = new("https://www.deribit.com/api/v2/");
    private const double PercentToDecimal = 100.0;

    public async Task<double?> FindCurrentImpliedVolatilityAsync(string underlyingSymbol, CancellationToken cancellationToken)
    {
        using var document = await MarketSourceResponses.ReadOrNothingAsync(async () =>
        {
            await using var stream = await httpClient.GetStreamAsync(
                $"public/get_index_price?index_name={underlyingSymbol.ToLowerInvariant()}dvol_usdc",
                cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        });
        return document is not null && document.RootElement.TryGetProperty("result", out var result) && result.TryGetProperty("index_price", out var indexPrice)
            ? indexPrice.GetDouble() / PercentToDecimal
            : null;
    }
}
