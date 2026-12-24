using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gateway.DeskModelContext;

public sealed record HedgeBacktestReading(
    string? Refusal,
    string? State,
    int MarketSamples,
    decimal Filled,
    decimal? AveragePrice,
    decimal? ArrivalPrice,
    decimal? PeriodTimeWeightedPrice,
    decimal? PeriodVolumeWeightedPrice,
    decimal PeriodTradedVolume,
    decimal? SlippageAgainstArrival,
    decimal? SlippageAgainstTimeWeightedPrice,
    decimal? SlippageAgainstVolumeWeightedPrice,
    bool FollowsVolumeProfile,
    IReadOnlyList<RemainingUnits> Remaining);

[McpServerToolType]
public sealed class HedgeBacktestTools(HedgeBacktester backtester)
{
    public const string MarketNotRecorded = "MarketNotRecorded";

    [McpServerTool(Name = "backtest_hedge", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Replays a hedge worked over time (TWAP, VWAP or POV) on the recorded spot and traded volume of an underlying, with the very rules of the live hedge order, and says what it would have filled, its average price, and its slippage in basis points against the arrival price and the time and volume weighted prices of the period. Reads the market history only; nothing is traded.")]
    public async Task<HedgeBacktestReading> BacktestHedgeAsync(
        [Description("Underlying symbol, for example BTC or ETH.")] string underlying,
        [Description("Buy or Sell.")] string side,
        [Description("Units of the underlying to hedge, for example 2.5.")] decimal units,
        [Description("Twap, Vwap (sliced along the volume recorded at the same hours of the five days before, as a Twap when none was recorded) or Pov.")] string strategy,
        [Description("Start of the period, ISO 8601 with its offset, for example 2026-12-22T09:00:00Z.")] string startsAt,
        [Description("End of the period, at most a day after its start and over since a minute.")] string endsAt,
        [Description("Seconds between two slices, between 1 and 3600.")] int sliceSeconds = 60,
        [Description("Limit price: no fill above it when buying, below it when selling.")] decimal? limitPrice = null,
        [Description("With Pov, the share of the traded volume to take, above 0 and at most 0.5: 0.1 is 10 percent.")] decimal participationRate = 0m,
        CancellationToken cancellationToken = default)
    {
        var period = await backtester.ReplayAsync(
            new HedgeToReplay(
                underlying,
                side,
                units,
                InstantOf(startsAt, nameof(startsAt)),
                InstantOf(endsAt, nameof(endsAt)),
                [new ReplayedSetting(strategy, participationRate)],
                sliceSeconds,
                limitPrice),
            cancellationToken);
        return period.Hedges is [var hedge, ..]
            ? new HedgeBacktestReading(
                hedge.Refusal,
                hedge.State,
                period.MarketSamples,
                hedge.Filled,
                hedge.AveragePrice,
                period.ArrivalPrice,
                period.PeriodTimeWeightedPrice,
                period.PeriodVolumeWeightedPrice,
                period.PeriodTradedVolume,
                hedge.SlippageAgainstArrival,
                hedge.SlippageAgainstTimeWeightedPrice,
                hedge.SlippageAgainstVolumeWeightedPrice,
                hedge.FollowsVolumeProfile,
                hedge.Remaining)
            : new HedgeBacktestReading(MarketNotRecorded, null, period.MarketSamples, 0m, null, null, null, null, 0m, null, null, null, false, []);
    }

    private static DateTimeOffset InstantOf(string text, string name) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant)
            ? instant
            : throw new McpException($"{name} must be an ISO 8601 instant.");
}
