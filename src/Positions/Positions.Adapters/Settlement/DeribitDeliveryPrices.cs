using System.Globalization;
using System.Text.Json;
using Positions.UseCases;

namespace Positions.Adapters.Settlement;

public sealed class DeribitDeliveryPrices(HttpClient httpClient) : IDeliveryPrices
{
    public static readonly Uri BaseAddress = new("https://www.deribit.com/api/v2/");
    private const int DeliveriesPerPage = 100;

    public async Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken)
    {
        try
        {
            for (var alreadyRead = 0; ; alreadyRead += DeliveriesPerPage)
            {
                await using var stream = await httpClient.GetStreamAsync(
                    $"public/get_delivery_prices?index_name={underlyingSymbol.ToLowerInvariant()}_usd&count={DeliveriesPerPage}&offset={alreadyRead}",
                    cancellationToken);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                var deliveries = DeliveriesOf(document.RootElement);
                if (deliveries.TryGetValue(expiryDate, out var deliveryPrice))
                {
                    return deliveryPrice;
                }

                if (deliveries.Count == 0 || deliveries.Keys.Min() < expiryDate)
                {
                    return null;
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static Dictionary<DateOnly, decimal> DeliveriesOf(JsonElement answer)
    {
        var deliveries = new Dictionary<DateOnly, decimal>();
        if (!answer.TryGetProperty("result", out var result) || !result.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
        {
            return deliveries;
        }

        foreach (var delivery in data.EnumerateArray())
        {
            if (delivery.TryGetProperty("date", out var date)
                && DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var deliveredOn)
                && delivery.TryGetProperty("delivery_price", out var price))
            {
                deliveries.TryAdd(deliveredOn, price.GetDecimal());
            }
        }

        return deliveries;
    }
}
