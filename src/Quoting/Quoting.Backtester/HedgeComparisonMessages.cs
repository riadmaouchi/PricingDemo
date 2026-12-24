using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester;

public sealed record HedgeSettingRequest(string? Strategy, decimal ParticipationRate = 0m);

public sealed record HedgeComparisonRequest(
    string? UnderlyingSymbol,
    string? Side,
    decimal Units,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    IReadOnlyList<HedgeSettingRequest?>? Settings,
    int SliceSeconds = HedgeComparisonRequest.LiveSliceSeconds,
    decimal? LimitPrice = null)
{
    public const int LiveSliceSeconds = 10;
}

public sealed record RemainingHedgeResponse(DateTimeOffset At, decimal Units);

public sealed record ComparedHedgeResponse(
    string Strategy,
    decimal ParticipationRate,
    bool FollowsVolumeProfile,
    string? Refusal,
    string? State,
    decimal Filled,
    decimal? AveragePrice,
    decimal? SlippageAgainstArrival,
    decimal? SlippageAgainstTimeWeightedPrice,
    decimal? SlippageAgainstVolumeWeightedPrice,
    IReadOnlyList<RemainingHedgeResponse> Remaining)
{
    public const int MostPoints = 200;

    public static ComparedHedgeResponse Of(ComparedHedge hedge) => new(
        hedge.Setting.Strategy.ToString(),
        hedge.Setting.ParticipationRate,
        hedge.FollowsVolumeProfile,
        hedge.Report.Refusal?.ToString(),
        hedge.Report.State?.ToString(),
        hedge.Report.Filled,
        hedge.Report.AveragePrice,
        hedge.Report.SlippageAgainstArrival,
        hedge.Report.SlippageAgainstTimeWeightedPrice,
        hedge.Report.SlippageAgainstVolumeWeightedPrice,
        PointsOf(hedge.Report.Remaining));

    private static IReadOnlyList<RemainingHedgeResponse> PointsOf(IReadOnlyList<RemainingHedge> remaining)
    {
        var step = Math.Max(1, (int)Math.Ceiling(remaining.Count / (double)MostPoints));
        return [.. remaining.Where((_, index) => index % step == 0 || index == remaining.Count - 1).Select(point => new RemainingHedgeResponse(point.At, point.Units))];
    }
}

public sealed record HedgeComparisonResponse(
    string UnderlyingSymbol,
    int MarketSamples,
    decimal? ArrivalPrice,
    decimal? PeriodTimeWeightedPrice,
    decimal? PeriodVolumeWeightedPrice,
    decimal PeriodTradedVolume,
    IReadOnlyList<ComparedHedgeResponse> Hedges)
{
    public static HedgeComparisonResponse Of(string underlyingSymbol, HedgeComparison comparison)
    {
        var period = comparison.Hedges.FirstOrDefault(hedge => hedge.Report.Refusal is null)?.Report;
        return new(
            underlyingSymbol,
            comparison.MarketSamples,
            period?.ArrivalPrice,
            period?.PeriodTimeWeightedPrice,
            period?.PeriodVolumeWeightedPrice,
            period?.PeriodTradedVolume ?? 0m,
            [.. comparison.Hedges.Select(ComparedHedgeResponse.Of)]);
    }
}
