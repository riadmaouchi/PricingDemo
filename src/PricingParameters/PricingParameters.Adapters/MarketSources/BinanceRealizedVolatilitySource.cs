using System.Globalization;
using System.Text.Json;

namespace PricingParameters.Adapters.MarketSources;

public sealed class BinanceRealizedVolatilitySource(HttpClient httpClient)
{
    public static readonly Uri BaseAddress = new("https://api.binance.com/");
    private const int ObservationDays = 31;
    private const int ClosePriceColumn = 4;
    private const double TradingDaysPerYear = 365.0;

    public async Task<double?> FindThirtyDayRealizedVolatilityAsync(string underlyingSymbol, CancellationToken cancellationToken)
    {
        using var document = await MarketSourceResponses.ReadOrNothingAsync(async () =>
        {
            await using var stream = await httpClient.GetStreamAsync($"api/v3/klines?symbol={underlyingSymbol}USDT&interval=1d&limit={ObservationDays}", cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        });
        if (document is null)
        {
            return null;
        }

        var closes = document.RootElement.EnumerateArray()
            .Select(candle => double.Parse(candle[ClosePriceColumn].GetString()!, CultureInfo.InvariantCulture))
            .ToArray();
        return AnnualizedVolatilityOfDailyCloses(closes);
    }

    public static double? AnnualizedVolatilityOfDailyCloses(IReadOnlyList<double> dailyCloses)
    {
        if (dailyCloses.Count < 3)
        {
            return null;
        }

        var logReturns = new double[dailyCloses.Count - 1];
        for (var day = 1; day < dailyCloses.Count; day++)
        {
            logReturns[day - 1] = Math.Log(dailyCloses[day] / dailyCloses[day - 1]);
        }

        var mean = logReturns.Average();
        var sampleVariance = logReturns.Sum(logReturn => (logReturn - mean) * (logReturn - mean)) / (logReturns.Length - 1);
        return Math.Sqrt(sampleVariance * TradingDaysPerYear);
    }
}
