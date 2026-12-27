using System.Globalization;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record UnderlyingStressMessage(string UnderlyingSymbol, double[] ProfitAndLoss, string[] EstimatedExpiries, int? WorstMove);

public sealed record DeskStressMessage(
    long MeasuredAtUnixMilliseconds,
    double[] SpotMovesInPercent,
    double[] VolatilityMovesInPoints,
    UnderlyingStressMessage[] Underlyings,
    double[] DeskProfitAndLoss,
    int? WorstMove)
{
    public static DeskStressMessage Of(DeskStressView view) =>
        new(
            view.MeasuredAt.ToUnixTimeMilliseconds(),
            view.SpotMovesInPercent,
            view.VolatilityMovesInPoints,
            [
                .. view.Underlyings.Select(underlying => new UnderlyingStressMessage(
                    underlying.UnderlyingSymbol,
                    AmountsOf(underlying.ProfitAndLoss),
                    [.. underlying.EstimatedExpiries.Select(expiry => expiry.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))],
                    underlying.WorstMove)),
            ],
            AmountsOf(view.DeskProfitAndLoss),
            view.WorstMove);

    private static double[] AmountsOf(decimal[] amounts) => [.. amounts.Select(amount => (double)amount)];
}
