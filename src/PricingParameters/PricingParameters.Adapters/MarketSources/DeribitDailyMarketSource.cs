using System.Globalization;
using System.Text.Json;
using PricingParameters.UseCases;

namespace PricingParameters.Adapters.MarketSources;

public sealed class DeribitDailyMarketSource(HttpClient httpClient, TimeProvider timeProvider) : IDailyMarketSource
{
    public const int DaysRead = 1_000;
    public const int DaysPerPriceRequest = 200;
    private const double PercentToDecimal = 100.0;
    private const int CloseOfAVolatilityCandle = 4;
    private static readonly TimeSpan LastHourOfADay = TimeSpan.FromHours(23);

    public async Task<IReadOnlyList<DailyMarket>> ListFinishedDaysAsync(string underlyingSymbol, CancellationToken cancellationToken)
    {
        if (!ImpliedOrRealizedVolatilitySource.HasADeribitVolatilityIndex(underlyingSymbol))
        {
            return [];
        }

        var today = new DateTimeOffset(timeProvider.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
        var prices = await PricesAtMidnightAsync(underlyingSymbol, today, cancellationToken);
        var volatilities = prices is null ? null : await VolatilitiesAtMidnightAsync(underlyingSymbol, today, cancellationToken);
        return prices is null || volatilities is null
            ? []
            : [.. prices.Where(price => volatilities.ContainsKey(price.Key)).OrderBy(price => price.Key).Select(price => new DailyMarket(price.Key, price.Value, volatilities[price.Key]))];
    }

    private async Task<Dictionary<DateOnly, double>?> PricesAtMidnightAsync(string underlyingSymbol, DateTimeOffset today, CancellationToken cancellationToken)
    {
        var prices = new Dictionary<DateOnly, double>();
        for (var daysAgo = DaysRead; daysAgo > 0; daysAgo -= DaysPerPriceRequest)
        {
            var from = today.AddDays(-daysAgo);
            var hours = await ReadAsync(
                $"public/get_tradingview_chart_data?instrument_name={underlyingSymbol}-PERPETUAL&resolution=60&{PeriodOf(from, from.AddDays(DaysPerPriceRequest).AddHours(-1))}",
                result => result.GetProperty("ticks").EnumerateArray().Zip(result.GetProperty("close").EnumerateArray(), (startsAt, close) => (StartsAt: InstantOf(startsAt), Close: close.GetDouble())).ToArray(),
                cancellationToken);
            if (hours is null)
            {
                return null;
            }

            foreach (var (startsAt, close) in hours.Where(hour => hour.StartsAt.TimeOfDay == LastHourOfADay))
            {
                prices[DateOnly.FromDateTime(startsAt.UtcDateTime)] = close;
            }
        }

        return prices;
    }

    private Task<Dictionary<DateOnly, double>?> VolatilitiesAtMidnightAsync(string underlyingSymbol, DateTimeOffset today, CancellationToken cancellationToken) =>
        ReadAsync(
            $"public/get_volatility_index_data?currency={underlyingSymbol}&resolution=1D&{PeriodOf(today.AddDays(-DaysRead), today.AddDays(-1))}",
            result => result.GetProperty("data").EnumerateArray().ToDictionary(
                candle => DateOnly.FromDateTime(InstantOf(candle[0]).UtcDateTime),
                candle => candle[CloseOfAVolatilityCandle].GetDouble() / PercentToDecimal),
            cancellationToken);

    private Task<TRead?> ReadAsync<TRead>(string request, Func<JsonElement, TRead> readFrom, CancellationToken cancellationToken)
        where TRead : class =>
        MarketSourceResponses.ReadOrNothingAsync(async () =>
        {
            await using var stream = await httpClient.GetStreamAsync(request, cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return document.RootElement.TryGetProperty("result", out var result) ? readFrom(result) : throw new JsonException("Deribit answered without a result.");
        });

    private static string PeriodOf(DateTimeOffset from, DateTimeOffset to) =>
        string.Create(CultureInfo.InvariantCulture, $"start_timestamp={from.ToUnixTimeMilliseconds()}&end_timestamp={to.ToUnixTimeMilliseconds()}");

    private static DateTimeOffset InstantOf(JsonElement milliseconds) => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds.GetInt64());
}
