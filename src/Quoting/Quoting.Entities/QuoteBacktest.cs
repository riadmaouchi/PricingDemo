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
    TimeSpan? MarketDataTolerance = null,
    QuoteBacktestDesk? Desk = null);

public sealed record QuoteBacktestDesk(
    AutoPricingRules Rules,
    ClientTiers Tiers,
    DeskRiskLimits RiskLimits,
    DeskGreekLimits GreekLimits,
    TimeSpan InventoryRefreshInterval);

public sealed record BacktestedTrade(Trade Trade, decimal EdgeAgainstTheFair, IReadOnlyList<MarkOutPoint> MarkOuts);

public sealed record QuoteBacktestReport(
    int Requests,
    IReadOnlyList<BacktestedTrade> Trades,
    int RefusedHits,
    decimal EdgeInDollars,
    IReadOnlyDictionary<long, decimal> MarkOutInDollarsByHorizon,
    decimal PeakDollarDelta,
    decimal PeakVegaPerVolatilityPoint,
    IReadOnlyDictionary<RiskRefusal, int> RiskRefusals)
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
        var desk = new ReplayedDesk();
        var streams = new PriorityQueue<ReplayedStream, (DateTimeOffset At, int Rank)>();
        foreach (var (rank, request) in requests.OrderBy(request => request.RequestedAt).ThenBy(request => request.RequestId).Index())
        {
            streams.Enqueue(new ReplayedStream(request, rank, pricedByOption.GetValueOrDefault(request.Option.OptionId, []), settings), (request.RequestedAt, rank));
        }

        while (streams.TryDequeue(out var stream, out var turn))
        {
            stream.AdvanceTo(turn.At, desk);
            if (stream.IsLive)
            {
                streams.Enqueue(stream, (turn.At + settings.RefreshInterval, stream.Rank));
            }
        }

        return new QuoteBacktestReport(
            requests.Count,
            desk.Trades,
            desk.RefusedHits,
            desk.Trades.Sum(trade => trade.EdgeAgainstTheFair * trade.Trade.Quantity),
            desk.Trades
                .SelectMany(trade => trade.MarkOuts.Select(point => (point.HorizonInMilliseconds, Dollars: point.DeskMarkOutPerPackage * trade.Trade.Quantity)))
                .GroupBy(point => point.HorizonInMilliseconds)
                .ToDictionary(horizon => horizon.Key, horizon => horizon.Sum(point => point.Dollars)),
            desk.PeakDollarDelta,
            desk.PeakVega,
            desk.RiskRefusals);
    }

    private readonly record struct HitOnItsWay(long Version, decimal SeenPrice, DateTimeOffset ArrivesAt);

    private sealed class ReplayedDesk
    {
        public DeskExposure Exposure { get; } = new();

        public List<BacktestedTrade> Trades { get; } = [];

        public Dictionary<RiskRefusal, int> RiskRefusals { get; } = [];

        public int RefusedHits { get; set; }

        public decimal PeakDollarDelta { get; private set; }

        public decimal PeakVega { get; private set; }

        public void Book(BacktestedTrade trade, IReadOnlyList<ChainGreeks> greeks)
        {
            Trades.Add(trade);
            Exposure.ForgetExpiredChains(trade.Trade.ExecutedAt);
            Exposure.Book(greeks);
            PeakDollarDelta = Math.Max(PeakDollarDelta, Exposure.ByUnderlying().Select(underlying => Math.Abs(underlying.DollarDelta)).DefaultIfEmpty().Max());
            PeakVega = Math.Max(PeakVega, Math.Abs(Exposure.NetVegaPerVolatilityPoint));
        }
    }

    private readonly record struct HeldInventory(decimal DollarDelta, decimal NetVega, DateTimeOffset ReadAt);

    private sealed class ReplayedStream
    {
        private readonly ReplayedRequest request;
        private readonly PricedInstant[] priced;
        private readonly QuoteBacktestSettings settings;
        private readonly QuoteStream stream;
        private readonly string? clientTier;
        private HitOnItsWay? hit;
        private HeldInventory? inventory;
        private double? deltaOfTheRule;
        private bool isRefusedByRisk;

        public ReplayedStream(ReplayedRequest request, int rank, PricedInstant[] priced, QuoteBacktestSettings settings)
        {
            this.request = request;
            this.priced = priced;
            this.settings = settings;
            Rank = rank;
            clientTier = settings.Desk?.Tiers.TierOf(request.ClientId);
            stream = new QuoteStream(
                request.RequestId,
                request.ClientId,
                request.Option,
                request.Quantity,
                request.RequestedAt,
                settings.StreamLifetime,
                settings.QuoteValidity,
                settings.MarketDataTolerance);
            stream.AdjustAutomaticPricing(
                settings.Desk?.Rules.PricingFor(request.Option.UnderlyingSymbol, request.Quantity, clientTier: clientTier) ?? settings.Pricing,
                request.RequestedAt);
        }

        public int Rank { get; }

        public bool IsLive => stream.IsOpen && !isRefusedByRisk;

        public void AdvanceTo(DateTimeOffset now, ReplayedDesk desk)
        {
            if (LatestAt(priced, now) is not { } latest)
            {
                stream.ExpireIfOver(now);
                return;
            }

            ApplyTheRules(latest.Inputs, now, desk.Exposure);
            stream.Reprice(latest.Inputs, now);
            hit ??= HitOn(stream.CurrentQuote, request, now + settings.ClientReaction);
            if (hit is not { } arrived || now < arrived.ArrivesAt)
            {
                return;
            }

            hit = null;
            if (RiskRefusalAt(now, desk.Exposure) is { } refusal)
            {
                isRefusedByRisk = true;
                desk.RiskRefusals[refusal] = desk.RiskRefusals.GetValueOrDefault(refusal) + 1;
                return;
            }

            if (stream.Accept(arrived.Version, request.Side, arrived.SeenPrice, request.RequestId, now).Trade is { } trade)
            {
                desk.Book(Measured(trade, latest.Inputs, priced), stream.DeskGreeksOf(trade.Side, trade.Quantity));
                return;
            }

            desk.RefusedHits++;
        }

        private void ApplyTheRules(OptionPricingInputs inputs, DateTimeOffset now, DeskExposure exposure)
        {
            if (settings.Desk is not { } desk || !double.IsFinite(inputs.Conditions.Delta))
            {
                return;
            }

            if (inventory is not { } read || now - read.ReadAt >= desk.InventoryRefreshInterval)
            {
                exposure.ForgetExpiredChains(now);
                read = new HeldInventory(
                    exposure.ByUnderlying().FirstOrDefault(underlying => underlying.UnderlyingSymbol == request.Option.UnderlyingSymbol)?.DollarDelta ?? 0m,
                    exposure.NetVegaPerVolatilityPoint,
                    now);
                inventory = read;
            }

            deltaOfTheRule ??= inputs.Conditions.Delta;
            var ruled = desk.Rules.PricingFor(
                request.Option.UnderlyingSymbol,
                request.Quantity,
                Math.Abs(deltaOfTheRule.Value),
                clientTier,
                new DeskInventory(
                    read.DollarDelta,
                    desk.GreekLimits.MaximumNetDollarDeltaPerUnderlying,
                    inputs.Conditions.Delta,
                    read.NetVega,
                    desk.GreekLimits.MaximumNetVegaPerVolatilityPoint,
                    inputs.Conditions.Vega));
            if (ruled != stream.AutomaticPricing)
            {
                stream.AdjustAutomaticPricing(ruled, now);
            }
        }

        private RiskRefusal? RiskRefusalAt(DateTimeOffset now, DeskExposure exposure)
        {
            if (settings.Desk is not { } desk || stream.CurrentQuote?.PriceFor(request.Side) is not { } price)
            {
                return null;
            }

            exposure.ForgetExpiredChains(now);
            return desk.RiskLimits.RefusalOfTrade(stream.ExposureAt(price, request.Quantity))
                ?? exposure.RefusalOf(stream.DeskGreeksOf(request.Side, request.Quantity), desk.GreekLimits);
        }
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
