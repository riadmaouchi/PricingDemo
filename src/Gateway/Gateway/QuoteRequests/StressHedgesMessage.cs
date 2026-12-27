using System.Globalization;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record HedgingOptionMessage(string OptionId, string ExpiryDate, double Strike, string Right);

public sealed record StressHedgeMessage(HedgingOptionMessage? Option, double OptionContracts, double UnderlyingUnits, double WorstLoss, double Cost)
{
    public static StressHedgeMessage Of(StressHedgeLine hedge) =>
        new(
            hedge.Option is { } option ? new HedgingOptionMessage(option.OptionId.ToString(), option.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), (double)option.Strike, option.Right) : null,
            (double)hedge.OptionContracts,
            (double)hedge.UnderlyingUnits,
            (double)hedge.WorstLoss,
            (double)hedge.Cost);
}

public sealed record StressHedgesMessage(
    string UnderlyingSymbol,
    long MeasuredAtUnixMilliseconds,
    double WorstLoss,
    StressHedgeMessage DeltaOnly,
    StressHedgeMessage UnderlyingOnly,
    StressHedgeMessage[] WithAnOption)
{
    public static StressHedgesMessage Of(StressHedgesView view) =>
        new(
            view.UnderlyingSymbol,
            view.MeasuredAt.ToUnixTimeMilliseconds(),
            (double)view.WorstLoss,
            StressHedgeMessage.Of(view.DeltaOnly),
            StressHedgeMessage.Of(view.UnderlyingOnly),
            [.. view.WithAnOption.Select(StressHedgeMessage.Of)]);
}
