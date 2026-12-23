namespace Quoting.Entities;

public readonly record struct PricedInstant(DateTimeOffset At, OptionPricingInputs Inputs);

public sealed record ReplayedRequest(
    Guid RequestId,
    string ClientId,
    QuotedOption Option,
    ClientSide Side,
    decimal Quantity,
    decimal WorstPriceAccepted,
    DateTimeOffset RequestedAt);

public sealed record QuoteBacktestSettings(
    AutomaticPricing Pricing,
    TimeSpan RefreshInterval,
    TimeSpan StreamLifetime,
    TimeSpan QuoteValidity,
    TimeSpan ClientReaction,
    TimeSpan? MarketDataTolerance = null);

public sealed record BacktestedTrade(Trade Trade, decimal EdgeAgainstTheFair, IReadOnlyList<MarkOutPoint> MarkOuts);

public sealed record QuoteBacktestReport(
    int Requests,
    IReadOnlyList<BacktestedTrade> Trades,
    int RefusedHits,
    decimal EdgeInDollars,
    IReadOnlyDictionary<long, decimal> MarkOutInDollarsByHorizon,
    decimal PeakDollarDelta,
    decimal PeakVegaPerVolatilityPoint)
{
    public decimal? HitRatio => Requests == 0 ? null : (decimal)Trades.Count / Requests;
}

public static class QuoteBacktest
{
    public static QuoteBacktestReport Run(
        IReadOnlyList<ReplayedRequest> requests,
        IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>> market,
        QuoteBacktestSettings settings)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.RefreshInterval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.ClientReaction, TimeSpan.Zero);
        var pricedByOption = market.ToDictionary(option => option.Key, option => option.Value.OrderBy(instant => instant.At).ToArray());
        var outcomes = requests
            .OrderBy(request => request.RequestedAt)
            .ThenBy(request => request.RequestId)
            .Select(request => Replay(request, pricedByOption.GetValueOrDefault(request.Option.OptionId, []), settings))
            .ToList();
        var traded = outcomes
            .Where(outcome => outcome.Trade is not null)
            .OrderBy(outcome => outcome.Trade!.Trade.ExecutedAt)
            .ToList();
        var trades = traded.Select(outcome => outcome.Trade!).ToList();
        var (peakDollarDelta, peakVega) = PeakExposureOf(traded);
        return new QuoteBacktestReport(
            requests.Count,
            trades,
            outcomes.Sum(outcome => outcome.RefusedHits),
            trades.Sum(trade => trade.EdgeAgainstTheFair * trade.Trade.Quantity),
            trades
                .SelectMany(trade => trade.MarkOuts.Select(point => (point.HorizonInMilliseconds, Dollars: point.DeskMarkOutPerPackage * trade.Trade.Quantity)))
                .GroupBy(point => point.HorizonInMilliseconds)
                .ToDictionary(horizon => horizon.Key, horizon => horizon.Sum(point => point.Dollars)),
            peakDollarDelta,
            peakVega);
    }

    private sealed record Outcome(BacktestedTrade? Trade, IReadOnlyList<ChainGreeks> DeskGreeks, int RefusedHits);

    private readonly record struct HitOnItsWay(long Version, decimal SeenPrice, DateTimeOffset ArrivesAt);

    private static Outcome Replay(ReplayedRequest request, PricedInstant[] priced, QuoteBacktestSettings settings)
    {
        var stream = new QuoteStream(
            request.RequestId,
            request.ClientId,
            request.Option,
            request.Quantity,
            request.RequestedAt,
            settings.StreamLifetime,
            settings.QuoteValidity,
            settings.MarketDataTolerance);
        stream.AdjustAutomaticPricing(settings.Pricing, request.RequestedAt);
        HitOnItsWay? hit = null;
        var refusedHits = 0;
        for (var now = request.RequestedAt; stream.IsOpen; now += settings.RefreshInterval)
        {
            if (LatestAt(priced, now) is not { } latest)
            {
                stream.ExpireIfOver(now);
                continue;
            }

            stream.Reprice(latest.Inputs, now);
            hit ??= HitOn(stream.CurrentQuote, request, now + settings.ClientReaction);
            if (hit is not { } arrived || now < arrived.ArrivesAt)
            {
                continue;
            }

            hit = null;
            if (stream.Accept(arrived.Version, request.Side, arrived.SeenPrice, request.RequestId, now).Trade is { } trade)
            {
                return new Outcome(Measured(trade, latest.Inputs, priced), stream.DeskGreeksOf(trade.Side, trade.Quantity), refusedHits);
            }

            refusedHits++;
        }

        return new Outcome(null, [], refusedHits);
    }

    private static HitOnItsWay? HitOn(ExecutableQuote? quote, ReplayedRequest request, DateTimeOffset arrivesAt) =>
        quote is { } executable
        && executable.PriceFor(request.Side) is { } price
        && (request.Side == ClientSide.Buy ? price <= request.WorstPriceAccepted : price >= request.WorstPriceAccepted)
            ? new HitOnItsWay(executable.Version, price, arrivesAt)
            : null;

    private static BacktestedTrade Measured(Trade trade, OptionPricingInputs inputs, PricedInstant[] priced)
    {
        var fair = decimal.Round((decimal)inputs.TheoreticalValue, 8);
        var markOuts = new List<MarkOutPoint>();
        foreach (var horizon in MarkOutSchedule.Default.Horizons)
        {
            var readAt = trade.ExecutedAt + horizon;
            if (priced[^1].At >= readAt && LatestAt(priced, readAt) is { } later && MarkOut.MidOf(later.Inputs) is { } mid)
            {
                markOuts.Add(MarkOut.PointOf(trade, horizon, mid, readAt));
            }
        }

        return new BacktestedTrade(trade, trade.Side == ClientSide.Buy ? trade.Price - fair : fair - trade.Price, markOuts);
    }

    private static (decimal DollarDelta, decimal Vega) PeakExposureOf(IReadOnlyList<Outcome> inTimeOrder)
    {
        var exposure = new DeskExposure();
        var peakDollarDelta = 0m;
        var peakVega = 0m;
        foreach (var outcome in inTimeOrder)
        {
            exposure.ForgetExpiredChains(outcome.Trade!.Trade.ExecutedAt);
            exposure.Book(outcome.DeskGreeks);
            peakDollarDelta = Math.Max(peakDollarDelta, exposure.ByUnderlying().Select(underlying => Math.Abs(underlying.DollarDelta)).DefaultIfEmpty().Max());
            peakVega = Math.Max(peakVega, Math.Abs(exposure.NetVegaPerVolatilityPoint));
        }

        return (peakDollarDelta, peakVega);
    }

    private static PricedInstant? LatestAt(PricedInstant[] inTimeOrder, DateTimeOffset now)
    {
        var (first, count) = (0, inTimeOrder.Length);
        while (count > 0)
        {
            var half = count / 2;
            if (inTimeOrder[first + half].At <= now)
            {
                first += half + 1;
                count -= half + 1;
            }
            else
            {
                count = half;
            }
        }

        return first == 0 ? null : inTimeOrder[first - 1];
    }
}
