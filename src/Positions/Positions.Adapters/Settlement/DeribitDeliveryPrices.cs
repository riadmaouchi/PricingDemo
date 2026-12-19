using System.Globalization;
using System.Text.Json;
using Positions.UseCases;

namespace Positions.Adapters.Settlement;

public sealed class DeribitDeliveryPrices(HttpClient httpClient) : IDeliveryPrices
{
    public static readonly Uri BaseAddress = new("https://www.deribit.com/api/v2/");
    private const int RecentDeliveries = 30;

    public async Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await httpClient.GetStreamAsync(
                $"public/get_delivery_prices?index_name={underlyingSymbol.ToLowerInvariant()}_usd&count={RecentDeliveries}",
                cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return DeliveryPriceOf(document.RootElement, expiryDate);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException)
        {
            return null;
        }
    }

    public static decimal? DeliveryPriceOf(JsonElement answer, DateOnly expiryDate)
    {
        if (!answer.TryGetProperty("result", out var result) || !result.TryGetProperty("data", out var deliveries) || deliveries.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var date = expiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var delivery in deliveries.EnumerateArray())
        {
            if (delivery.TryGetProperty("date", out var deliveredOn) && deliveredOn.GetString() == date && delivery.TryGetProperty("delivery_price", out var price))
            {
                return price.GetDecimal();
            }
        }

        return null;
    }
}
