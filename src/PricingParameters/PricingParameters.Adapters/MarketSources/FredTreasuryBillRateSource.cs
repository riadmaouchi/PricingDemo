using System.Globalization;
using PricingParameters.UseCases;

namespace PricingParameters.Adapters.MarketSources;

public sealed class FredTreasuryBillRateSource(HttpClient httpClient, FredObservations publishedObservations, TimeProvider timeProvider) : IRiskFreeRateSource
{
    public static readonly Uri BaseAddress = new("https://fred.stlouisfed.org/");
    private const string ThreeMonthTreasuryBillSeries = "DGS3MO";
    private const double PercentToDecimal = 100.0;
    private static readonly TimeSpan ObservationWindow = TimeSpan.FromDays(30);

    public async Task<double?> FindCurrentRiskFreeRateAsync(CancellationToken cancellationToken)
    {
        if (publishedObservations.HasKey)
        {
            return await publishedObservations.FindLatestPercentageAsync(ThreeMonthTreasuryBillSeries, cancellationToken);
        }

        var firstObservationDate = (timeProvider.GetUtcNow() - ObservationWindow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var csv = await MarketSourceResponses.ReadOrNothingAsync(
            () => httpClient.GetStringAsync($"graph/fredgraph.csv?id={ThreeMonthTreasuryBillSeries}&cosd={firstObservationDate}", cancellationToken));
        return csv is null ? null : FindLatestPublishedRate(csv);
    }

    public static double? FindLatestPublishedRate(string csv)
    {
        foreach (var line in csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Reverse())
        {
            var columns = line.Split(',');
            if (columns.Length == 2 && double.TryParse(columns[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
            {
                return percent / PercentToDecimal;
            }
        }

        return null;
    }
}
