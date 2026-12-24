using Orleans.Concurrency;
using Quoting.Adapters;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

[StatelessWorker]
public sealed class HedgeBacktestGrain(RecordedMarketBenchmarks recordedMarket) : Grain, IHedgeBacktestGrain
{
    public static readonly TimeSpan ShortestSlice = TimeSpan.FromSeconds(1);

    public async Task<HedgeBacktestView> RunAsync(HedgeBacktestTerms terms)
    {
        if (!Enum.TryParse<HedgeSide>(terms.Side, ignoreCase: false, out var side) || !Enum.IsDefined(side)
            || !Enum.TryParse<SlicingStrategy>(terms.Strategy, ignoreCase: false, out var strategy) || !Enum.IsDefined(strategy))
        {
            throw new ArgumentException($"Side {terms.Side} or strategy {terms.Strategy} is unknown.", nameof(terms));
        }

        if (terms.SliceInterval < ShortestSlice)
        {
            throw new ArgumentException($"A slice lasts at least {ShortestSlice.TotalSeconds} second.", nameof(terms));
        }

        var schedule = new SlicingSchedule(strategy, side, terms.Units, terms.StartsAt, terms.EndsAt, terms.LimitPrice, terms.ParticipationRate, null);
        var underlying = terms.UnderlyingSymbol.Trim().ToUpperInvariant();
        var market = await recordedMarket.SpotSamplesAsync(underlying, terms.StartsAt - HedgeOrder.ClosingWindow, terms.EndsAt + HedgeOrder.ClosingWindow, CancellationToken.None);
        var tradedSeconds = await recordedMarket.TradedSecondsAsync(underlying, terms.StartsAt - HedgeOrder.TradedVolumeLookBack, terms.EndsAt, CancellationToken.None);
        var profile = strategy == SlicingStrategy.Vwap ? await recordedMarket.VolumeProfileAsync(underlying, terms.StartsAt, terms.EndsAt, CancellationToken.None) : null;
        if (market is null)
        {
            return new HedgeBacktestView("MarketNotRecorded", null, 0, 0m, null, null, null, null, null, []);
        }

        var report = HedgeBacktest.Run(schedule with { Profile = profile }, market, terms.SliceInterval, tradedSeconds);
        return new HedgeBacktestView(
            report.Refusal?.ToString(),
            report.State?.ToString(),
            market.Count,
            report.Filled,
            report.AveragePrice,
            report.ArrivalPrice,
            report.PeriodTimeWeightedPrice,
            report.SlippageAgainstArrival,
            report.SlippageAgainstTimeWeightedPrice,
            [.. report.Remaining.Select(point => new HedgeBacktestRemaining(point.At, point.Units))],
            report.PeriodVolumeWeightedPrice,
            report.SlippageAgainstVolumeWeightedPrice,
            report.PeriodTradedVolume,
            profile is not null);
    }
}
