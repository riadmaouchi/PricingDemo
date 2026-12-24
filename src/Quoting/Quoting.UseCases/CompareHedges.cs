using Quoting.Entities;

namespace Quoting.UseCases;

public sealed record HedgeSetting(SlicingStrategy Strategy, decimal ParticipationRate = 0m);

public sealed record HedgeToCompare(
    string UnderlyingSymbol,
    HedgeSide Side,
    decimal Units,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    TimeSpan SliceInterval,
    decimal? LimitPrice,
    IReadOnlyList<HedgeSetting> Settings);

public sealed record ComparedHedge(HedgeSetting Setting, bool FollowsVolumeProfile, HedgeBacktestReport Report);

public sealed record HedgeComparison(int MarketSamples, IReadOnlyList<ComparedHedge> Hedges);

public sealed class CompareHedges(IRecordedMarket recordedMarket)
{
    public async Task<HedgeComparison?> RunAsync(HedgeToCompare hedge, CancellationToken cancellationToken)
    {
        var readingMarket = recordedMarket.SpotSamplesAsync(hedge.UnderlyingSymbol, hedge.StartsAt - HedgeOrder.ClosingWindow, hedge.EndsAt + HedgeOrder.ClosingWindow, cancellationToken);
        var readingTrades = recordedMarket.TradedSecondsAsync(hedge.UnderlyingSymbol, hedge.StartsAt - HedgeOrder.TradedVolumeLookBack, hedge.EndsAt, cancellationToken);
        var readingProfile = hedge.Settings.Any(setting => setting.Strategy == SlicingStrategy.Vwap)
            ? recordedMarket.VolumeProfileAsync(hedge.UnderlyingSymbol, hedge.StartsAt, hedge.EndsAt, cancellationToken)
            : Task.FromResult<VolumeProfile?>(null);
        await Task.WhenAll(readingMarket, readingTrades, readingProfile);
        if (await readingMarket is not { } market)
        {
            return null;
        }

        var tradedSeconds = await readingTrades;
        var profile = await readingProfile;
        return new HedgeComparison(market.Count, market.Count == 0 ? [] : [.. hedge.Settings.Select(Replayed)]);

        ComparedHedge Replayed(HedgeSetting setting)
        {
            var followed = setting.Strategy == SlicingStrategy.Vwap ? profile : null;
            var schedule = new SlicingSchedule(setting.Strategy, hedge.Side, hedge.Units, hedge.StartsAt, hedge.EndsAt, hedge.LimitPrice, setting.ParticipationRate, followed);
            return new ComparedHedge(setting, followed is not null, HedgeBacktest.Run(schedule, market, hedge.SliceInterval, tradedSeconds));
        }
    }
}
