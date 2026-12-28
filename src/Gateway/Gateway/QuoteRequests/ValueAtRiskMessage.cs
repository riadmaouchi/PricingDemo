using System.Globalization;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record DayOfLossMessage(string Day, double ProfitAndLoss);

public sealed record HistoricalLossesMessage(
    int Days,
    string FirstDay,
    string LastDay,
    double At95Percent,
    double At99Percent,
    double ExpectedShortfall,
    DayOfLossMessage[] WorstDays);

public sealed record CrisisMessage(string Name, string FirstDay, string LastDay, double ProfitAndLoss);

public sealed record ReplayedCrisesMessage(string[] Underlyings, CrisisMessage[] Lines);

public sealed record ValueAtRiskMessage(
    long MeasuredAtUnixMilliseconds,
    HistoricalLossesMessage? Losses,
    string[] CoveredUnderlyings,
    string[] UnderlyingsWithoutHistory,
    string[] EstimatedUnderlyings,
    ReplayedCrisesMessage? Crises)
{
    public static ValueAtRiskMessage Of(ValueAtRiskView view) =>
        new(
            view.MeasuredAt.ToUnixTimeMilliseconds(),
            view.Losses is { } losses
                ? new HistoricalLossesMessage(
                    losses.Days,
                    DayOf(losses.FirstDay),
                    DayOf(losses.LastDay),
                    (double)losses.At95Percent,
                    (double)losses.At99Percent,
                    (double)losses.ExpectedShortfall,
                    [.. losses.WorstDays.Select(day => new DayOfLossMessage(DayOf(day.Day), (double)day.ProfitAndLoss))])
                : null,
            view.CoveredUnderlyings,
            view.UnderlyingsWithoutHistory,
            view.EstimatedUnderlyings,
            view.Crises is { } crises
                ? new ReplayedCrisesMessage(crises.Underlyings, [.. crises.Lines.Select(line => new CrisisMessage(line.Name, DayOf(line.FirstDay), DayOf(line.LastDay), (double)line.ProfitAndLoss))])
                : null);

    private static string DayOf(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
