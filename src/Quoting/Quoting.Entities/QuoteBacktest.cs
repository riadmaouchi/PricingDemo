namespace Quoting.Entities;

public readonly record struct PricedInstant(DateTimeOffset At, OptionPricingInputs Inputs);

public sealed record ReplayedRequest(
    Guid RequestId,
    string ClientId,
    QuotedStrategy Strategy,
    ClientSide Side,
    decimal Quantity,
    decimal WorstPriceAccepted,
    DateTimeOffset RequestedAt,
    bool TakesAPart = false);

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
    IReadOnlyDictionary<RiskRefusal, int> RiskRefusals,
    int PartialFills)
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
            streams.Enqueue(new ReplayedStream(request, rank, pricedByOption, settings), (request.RequestedAt, rank));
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
            desk.RiskRefusals,
            desk.PartialFills);
    }

    private readonly record struct HitOnItsWay(long Version, decimal SeenPrice, DateTimeOffset ArrivesAt);

    private sealed class ReplayedDesk
    {
        private readonly List<ReplayedStream> admitted = [];

        public DeskExposure Exposure { get; } = new();

        public List<BacktestedTrade> Trades { get; } = [];

        public Dictionary<RiskRefusal, int> RiskRefusals { get; } = [];

        public int RefusedHits { get; set; }

        public int PartialFills { get; set; }

        public decimal PeakDollarDelta { get; private set; }

        public decimal PeakVega { get; private set; }

        public int OpenRequestsOf(string clientId, DateTimeOffset now) => admitted.Count(stream => stream.ClientId == clientId && stream.IsOpenAt(now));

        public void Admit(ReplayedStream stream) => admitted.Add(stream);

        public void Refuse(RiskRefusal refusal) => RiskRefusals[refusal] = RiskRefusals.GetValueOrDefault(refusal) + 1;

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
        private readonly PricedInstant[][] pricedByLeg;
        private readonly QuoteBacktestSettings settings;
        private readonly QuoteStream stream;
        private readonly string? clientTier;
        private HitOnItsWay? hit;
        private HeldInventory? inventory;
        private double? deltaOfTheRule;
        private decimal quantity;
        private bool isAdmitted;
        private bool isRefusedByRisk;

        public ReplayedStream(ReplayedRequest request, int rank, Dictionary<Guid, PricedInstant[]> pricedByOption, QuoteBacktestSettings settings)
        {
            this.request = request;
            pricedByLeg = [.. request.Strategy.Legs.Select(leg => pricedByOption.GetValueOrDefault(leg.Option.OptionId, []))];
            quantity = request.Quantity;
            this.settings = settings;
            Rank = rank;
            clientTier = settings.Desk?.Tiers.TierOf(request.ClientId);
            stream = new QuoteStream(
                request.RequestId,
                request.ClientId,
                request.Strategy,
                request.Quantity,
                request.RequestedAt,
                settings.StreamLifetime,
                settings.QuoteValidity,
                settings.MarketDataTolerance);
            stream.AdjustAutomaticPricing(
                settings.Desk?.Rules.PricingFor(request.Strategy.FirstOption.UnderlyingSymbol, request.Quantity, clientTier: clientTier) ?? settings.Pricing,
                request.RequestedAt);
        }

        public int Rank { get; }

        public string ClientId => request.ClientId;

        public bool IsLive => stream.IsOpen && !isRefusedByRisk;

        public bool IsOpenAt(DateTimeOffset now) => IsLive && now < stream.ExpiresAt;

        public void AdvanceTo(DateTimeOffset now, ReplayedDesk desk)
        {
            if (!isAdmitted && !IsAdmittedBy(desk, now))
            {
                return;
            }

            if (LegInputsAt(now) is not { } legInputs)
            {
                stream.ExpireIfOver(now);
                return;
            }

            if (request.Strategy.IsSingleOption)
            {
                ApplyTheRules(legInputs[request.Strategy.FirstOption.OptionId], now, desk.Exposure);
            }

            stream.Reprice(legInputs, now);
            hit ??= HitOn(stream.CurrentQuote, request, now + settings.ClientReaction);
            if (hit is not { } arrived || now < arrived.ArrivesAt)
            {
                return;
            }

            hit = null;
            if (RiskRefusalAt(now, desk.Exposure) is { } refusal)
            {
                desk.Refuse(refusal);
                TakeThePartOffered(desk.Exposure);
                return;
            }

            if (stream.Accept(arrived.Version, request.Side, arrived.SeenPrice, request.RequestId, now, quantity).Trade is { } trade)
            {
                desk.Book(Measured(trade, legInputs), stream.DeskGreeksOf(trade.Side, trade.Quantity));
                desk.PartialFills += trade.Quantity < request.Quantity ? 1 : 0;
                return;
            }

            desk.RefusedHits++;
        }

        private bool IsAdmittedBy(ReplayedDesk desk, DateTimeOffset now)
        {
            var contracts = request.Quantity * request.Strategy.Legs.Sum(leg => leg.Ratio);
            if (settings.Desk?.RiskLimits.RefusalOfRequest(contracts, desk.OpenRequestsOf(request.ClientId, now), isDeskHalted: false) is { } refusal)
            {
                desk.Refuse(refusal);
                isRefusedByRisk = true;
                return false;
            }

            desk.Admit(this);
            isAdmitted = true;
            return true;
        }

        private Dictionary<Guid, OptionPricingInputs>? LegInputsAt(DateTimeOffset now)
        {
            var legInputs = new Dictionary<Guid, OptionPricingInputs>();
            foreach (var (leg, priced) in request.Strategy.Legs.Zip(pricedByLeg))
            {
                if (LatestAt(priced, now) is not { } latest)
                {
                    return null;
                }

                legInputs[leg.Option.OptionId] = latest.Inputs;
            }

            return legInputs;
        }

        private void TakeThePartOffered(DeskExposure exposure)
        {
            if (request.TakesAPart
                && settings.Desk is { } desk
                && stream.CurrentQuote?.PriceFor(request.Side) is { } price
                && stream.PartOf(Math.Min(
                    desk.RiskLimits.AcceptableShareOf(stream.ExposureAt(price)),
                    exposure.AcceptableShareOf(stream.DeskGreeksOf(request.Side), desk.GreekLimits))) is { } part
                && part < quantity)
            {
                quantity = part;
                return;
            }

            isRefusedByRisk = true;
        }

        private BacktestedTrade Measured(Trade trade, Dictionary<Guid, OptionPricingInputs> legInputs)
        {
            var fair = decimal.Round((decimal)request.Strategy.PackageInputs(legInputs).TheoreticalValue, 8);
            var markOuts = new List<MarkOutPoint>();
            foreach (var horizon in MarkOutSchedule.Default.Horizons)
            {
                var readAt = trade.ExecutedAt + horizon;
                if (PackageMidAt(readAt) is { } mid)
                {
                    markOuts.Add(MarkOut.PointOf(trade, horizon, mid, readAt));
                }
            }

            return new BacktestedTrade(trade, trade.Side == ClientSide.Buy ? trade.Price - fair : fair - trade.Price, markOuts);
        }

        private decimal? PackageMidAt(DateTimeOffset readAt)
        {
            if (pricedByLeg.Any(priced => priced[^1].At < readAt) || LegInputsAt(readAt) is not { } legInputs)
            {
                return null;
            }

            var legMids = new Dictionary<Guid, decimal>();
            foreach (var (optionId, inputs) in legInputs)
            {
                if (MarkOut.MidOf(inputs) is { } mid)
                {
                    legMids[optionId] = mid;
                }
            }

            return MarkOut.PackageMidOf(request.Strategy, legMids);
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
                    exposure.ByUnderlying().FirstOrDefault(underlying => underlying.UnderlyingSymbol == request.Strategy.FirstOption.UnderlyingSymbol)?.DollarDelta ?? 0m,
                    exposure.NetVegaPerVolatilityPoint,
                    now);
                inventory = read;
            }

            deltaOfTheRule ??= inputs.Conditions.Delta;
            var ruled = desk.Rules.PricingFor(
                request.Strategy.FirstOption.UnderlyingSymbol,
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
            return desk.RiskLimits.RefusalOfTrade(stream.ExposureAt(price, quantity))
                ?? exposure.RefusalOf(stream.DeskGreeksOf(request.Side, quantity), desk.GreekLimits);
        }
    }

    private static HitOnItsWay? HitOn(ExecutableQuote? quote, ReplayedRequest request, DateTimeOffset arrivesAt) =>
        quote is { } executable
        && executable.PriceFor(request.Side) is { } price
        && (request.Side == ClientSide.Buy ? price <= request.WorstPriceAccepted : price >= request.WorstPriceAccepted)
            ? new HitOnItsWay(executable.Version, price, arrivesAt)
            : null;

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
