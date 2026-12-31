namespace Quoting.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Quoting.StreamRequest")]
public sealed record StreamRequest(
    [property: Id(0)] string ClientId,
    [property: Id(1)] Guid OptionId,
    [property: Id(2)] string UnderlyingSymbol,
    [property: Id(3)] DateOnly ExpiryDate,
    [property: Id(4)] decimal Strike,
    [property: Id(5)] string Right,
    [property: Id(6)] decimal Quantity,
    [property: Id(7)] string? StrategyName = null,
    [property: Id(8)] StrategyLegRequest[]? Legs = null,
    [property: Id(9)] string? ClientName = null,
    [property: Id(10)] bool HedgesDelta = false);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.StrategyLegRequest")]
public sealed record StrategyLegRequest(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] decimal Strike,
    [property: Id(2)] string Right,
    [property: Id(3)] int Ratio,
    [property: Id(4)] string Direction,
    [property: Id(5)] DateOnly? ExpiryDate = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.QuoteStreamView")]
public sealed record QuoteStreamView(
    [property: Id(0)] Guid RequestId,
    [property: Id(1)] string ClientId,
    [property: Id(2)] Guid OptionId,
    [property: Id(3)] string UnderlyingSymbol,
    [property: Id(4)] DateOnly ExpiryDate,
    [property: Id(5)] decimal Strike,
    [property: Id(6)] string Right,
    [property: Id(7)] decimal Quantity,
    [property: Id(8)] string Status,
    [property: Id(9)] string Mode,
    [property: Id(10)] int HalfSpreadInTicks,
    [property: Id(11)] int SkewInTicks,
    [property: Id(12)] decimal? Bid,
    [property: Id(13)] decimal? Ask,
    [property: Id(14)] long QuoteVersion,
    [property: Id(15)] DateTimeOffset? ValidUntil,
    [property: Id(16)] double TheoreticalValue,
    [property: Id(17)] decimal TickSize,
    [property: Id(18)] DateTimeOffset ExpiresAt,
    [property: Id(19)] string? TradeSide,
    [property: Id(20)] decimal? TradePrice,
    [property: Id(21)] int SizeTicksOnBid,
    [property: Id(22)] int SizeTicksOnAsk,
    [property: Id(23)] decimal? ScreenBid,
    [property: Id(24)] decimal? ScreenAsk,
    [property: Id(25)] string? RejectionReason,
    [property: Id(26)] QuoteStreamDecision[] Decisions,
    [property: Id(27)] string StrategyName,
    [property: Id(28)] StrategyLegRequest[] Legs,
    [property: Id(29)] double VolatilityShift = 0,
    [property: Id(30)] LegPricingView[]? PricedWith = null,
    [property: Id(31)] decimal DeskDollarDeltaIfClientBuys = 0m,
    [property: Id(32)] decimal DeskVegaIfClientBuys = 0m,
    [property: Id(33)] string? ClientName = null,
    [property: Id(34)] bool HedgesDelta = false,
    [property: Id(35)] DeltaHedgeView? DeltaHedge = null,
    [property: Id(36)] LegQuoteLine[]? ManualLegQuotes = null,
    [property: Id(37)] LastLookView? LastLook = null,
    [property: Id(38)] string[]? ClientActions = null,
    [property: Id(39)] string[]? TraderActions = null,
    [property: Id(40)] string? HandledBy = null,
    [property: Id(41)] Guid? TradeId = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.LastLookView")]
public sealed record LastLookView(
    [property: Id(0)] TimeSpan QuoteValidity,
    [property: Id(1)] TimeSpan MarketDataTolerance,
    [property: Id(2)] LastLookHitLine[] Hits);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.LastLookHitLine")]
public sealed record LastLookHitLine(
    [property: Id(0)] DateTimeOffset At,
    [property: Id(1)] string Side,
    [property: Id(2)] long SeenVersion,
    [property: Id(3)] decimal? SeenPrice,
    [property: Id(4)] long? ServedVersion,
    [property: Id(5)] decimal? ServedPrice,
    [property: Id(6)] string Outcome,
    [property: Id(7)] decimal? ImprovementForTheClient,
    [property: Id(8)] string? Refusal);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.LegQuoteLine")]
public sealed record LegQuoteLine(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] decimal Bid,
    [property: Id(2)] decimal Ask);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeltaHedgeView")]
public sealed record DeltaHedgeView(
    [property: Id(0)] string Side,
    [property: Id(1)] decimal Units,
    [property: Id(2)] decimal Price);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.LegPricingView")]
public sealed record LegPricingView(
    [property: Id(0)] Guid OptionId,
    [property: Id(1)] double TheoreticalValue,
    [property: Id(2)] double ModelVolatility,
    [property: Id(3)] double Vega,
    [property: Id(4)] double Forward,
    [property: Id(5)] double SpotPrice,
    [property: Id(6)] long ParametersVersion,
    [property: Id(7)] string? VolatilitySource,
    [property: Id(8)] string? CarrySource,
    [property: Id(9)] double MarketTheoreticalValue = double.NaN,
    [property: Id(10)] long DeskMarksVersion = 0,
    [property: Id(11)] decimal? ScreenBid = null,
    [property: Id(12)] decimal? ScreenAsk = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.QuoteStreamDecision")]
public sealed record QuoteStreamDecision(
    [property: Id(0)] DateTimeOffset At,
    [property: Id(1)] string DecidedBy,
    [property: Id(2)] string Kind,
    [property: Id(3)] string Detail);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.AcceptanceOutcome")]
public sealed record AcceptanceOutcome(
    [property: Id(0)] bool IsAccepted,
    [property: Id(1)] string? Rejection,
    [property: Id(2)] Guid? TradeId,
    [property: Id(3)] decimal? Price,
    [property: Id(4)] decimal? AcceptableQuantity = null)
{
    public const string NotRecorded = "TradeNotRecorded";

    public const string Unconfirmed = "TradeUnconfirmed";
}

[GenerateSerializer]
[Alias("Quoting.QuoteStreamUnavailableException")]
public sealed class QuoteStreamUnavailableException : Exception
{
    public QuoteStreamUnavailableException()
    {
    }

    public QuoteStreamUnavailableException(string message)
        : base(message)
    {
    }

    public QuoteStreamUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

[GenerateSerializer]
[Alias("Quoting.QuoteRequestRefusedException")]
public sealed class QuoteRequestRefusedException : Exception
{
    public QuoteRequestRefusedException()
    {
    }

    public QuoteRequestRefusedException(string message)
        : base(message)
    {
    }

    public QuoteRequestRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskQuotingStatus")]
public sealed record DeskQuotingStatus(
    [property: Id(0)] bool IsHalted,
    [property: Id(1)] DateTimeOffset? HaltedAt,
    [property: Id(2)] string? HaltedBy,
    [property: Id(3)] string? Reason,
    [property: Id(4)] IReadOnlyList<DeskUnderlyingExposure>? Exposure = null,
    [property: Id(5)] decimal NetVegaPerVolatilityPoint = 0m,
    [property: Id(6)] decimal MaximumNetDollarDeltaPerUnderlying = 0m,
    [property: Id(7)] decimal MaximumNetVegaPerVolatilityPoint = 0m,
    [property: Id(8)] DateTimeOffset? AbsenceHaltAt = null,
    [property: Id(9)] IReadOnlyList<DeskHedgeLine>? Hedges = null,
    [property: Id(10)] decimal WorstStressLoss = 0m,
    [property: Id(11)] decimal MaximumStressLoss = 0m,
    [property: Id(12)] DeskExpiryVega? LargestExpiryVega = null,
    [property: Id(13)] decimal MaximumNetVegaPerExpiry = 0m,
    [property: Id(14)] DeskNearExpiryLoss? LargestNearExpiryLoss = null,
    [property: Id(15)] decimal NearExpiryLossToWarnAt = 0m,
    [property: Id(16)] IReadOnlyList<DeskLiftedHalt>? LiftedHalts = null,
    [property: Id(17)] IReadOnlyList<DeskLimitRaise>? LimitRaises = null,
    [property: Id(18)] IReadOnlyList<AwaitedHedgeLine>? AwaitedHedges = null,
    [property: Id(19)] string[]? PresentTraders = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskLimitRaise")]
public sealed record DeskLimitRaise(
    [property: Id(0)] Guid RaiseId,
    [property: Id(1)] string Limit,
    [property: Id(2)] decimal UsualLimit,
    [property: Id(3)] decimal RaisedTo,
    [property: Id(4)] string Reason,
    [property: Id(5)] string AskedById,
    [property: Id(6)] string AskedBy,
    [property: Id(7)] DateTimeOffset AskedAt,
    [property: Id(8)] DateTimeOffset EndsAt,
    [property: Id(9)] string? ApprovedById = null,
    [property: Id(10)] string? ApprovedBy = null,
    [property: Id(11)] DateTimeOffset? ApprovedAt = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskLiftedHalt")]
public sealed record DeskLiftedHalt(
    [property: Id(0)] DateTimeOffset HaltedAt,
    [property: Id(1)] string HaltedBy,
    [property: Id(2)] string Reason,
    [property: Id(3)] DateTimeOffset LiftedAt,
    [property: Id(4)] string LiftedBy);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskNearExpiryLoss")]
public sealed record DeskNearExpiryLoss(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] DateOnly ExpiryDate,
    [property: Id(2)] decimal Loss);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskExpiryVega")]
public sealed record DeskExpiryVega(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] DateOnly ExpiryDate,
    [property: Id(2)] decimal VegaPerVolatilityPoint);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeVenueShare")]
public sealed record HedgeVenueShare(
    [property: Id(0)] string Venue,
    [property: Id(1)] decimal Units,
    [property: Id(2)] decimal Price,
    [property: Id(3)] decimal Fees);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskHedgeLine")]
public sealed record DeskHedgeLine(
    [property: Id(0)] Guid HedgeId,
    [property: Id(1)] string UnderlyingSymbol,
    [property: Id(2)] string Side,
    [property: Id(3)] decimal Units,
    [property: Id(4)] decimal Price,
    [property: Id(5)] string Venue,
    [property: Id(6)] DateTimeOffset ExecutedAt,
    [property: Id(7)] string DecidedBy,
    [property: Id(8)] decimal Fees = 0m,
    [property: Id(9)] IReadOnlyList<HedgeVenueShare>? Shares = null,
    [property: Id(10)] HedgeRoutingLine? Routing = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeOutcome")]
public sealed record HedgeOutcome(
    [property: Id(0)] bool IsExecuted,
    [property: Id(1)] string? Refusal,
    [property: Id(2)] DeskHedgeLine? Hedge);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskUnderlyingExposure")]
public sealed record DeskUnderlyingExposure(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] decimal DollarDelta,
    [property: Id(2)] decimal VegaPerVolatilityPoint);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskChainGreeks")]
public sealed record DeskChainGreeks(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] DateOnly ExpiryDate,
    [property: Id(2)] decimal DollarDelta,
    [property: Id(3)] decimal VegaPerVolatilityPoint,
    [property: Id(4)] DeskHeldUnits[]? HeldUnits = null);

[Alias("Quoting.IQuoteStreamGrain")]
public interface IQuoteStreamGrain : IGrainWithGuidKey
{
    [Alias("Open")]
    Task<QuoteStreamView> OpenAsync(StreamRequest request);

    [Alias("Watch")]
    IAsyncEnumerable<QuoteStreamView> WatchAsync(CancellationToken cancellationToken);

    [Alias("Describe")]
    Task<QuoteStreamView> DescribeAsync();

    [Alias("Accept")]
    Task<AcceptanceOutcome> AcceptAsync(long quoteVersion, string side, decimal? seenPrice);

    [Alias("AcceptPart")]
    Task<AcceptanceOutcome> AcceptPartAsync(long quoteVersion, string side, decimal? seenPrice, decimal quantity);

    [Alias("Cancel")]
    Task CancelAsync();

    [Alias("AdjustAutomaticPricing")]
    Task AdjustAutomaticPricingAsync(int halfSpreadInTicks, int skewInTicks, string decidedBy);

    [Alias("PriceManually")]
    Task PriceManuallyAsync(decimal? bid, decimal? ask, string decidedBy);

    [Alias("PriceByLeg")]
    Task PriceByLegAsync(LegQuoteLine[] legs, string decidedBy);

    [Alias("ShiftVolatility")]
    Task ShiftVolatilityAsync(double volatilityPoints, string decidedBy);

    [Alias("Pull")]
    Task PullAsync(string decidedBy);

    [Alias("Resume")]
    Task ResumeAsync(string decidedBy);

    [Alias("Reject")]
    Task RejectAsync(string reason, string decidedBy);

    [Alias("Assign")]
    Task AssignAsync(string? trader, string decidedBy);

    [Alias("DescribeTradeRisk")]
    Task<TradeRiskView?> DescribeTradeRiskAsync();
}

[Alias("Quoting.IQuoteBlotterGrain")]
public interface IQuoteBlotterGrain : IGrainWithStringKey
{
    const string Desk = "desk";
    const string InvalidAutoPricingRules = "InvalidAutoPricingRules";
    const string InvalidClientTier = "InvalidClientTier";
    const string UnknownLimit = "UnknownLimit";

    [Alias("Record")]
    Task RecordAsync(QuoteStreamView view);

    [Alias("Watch")]
    IAsyncEnumerable<IReadOnlyList<QuoteStreamView>> WatchAsync(CancellationToken cancellationToken);

    [Alias("WatchChanges")]
    IAsyncEnumerable<BlotterChanges> WatchChangesAsync(CancellationToken cancellationToken);

    [Alias("Admit")]
    Task<string?> AdmitAsync(string clientId, decimal quantity);

    [Alias("HaltQuoting")]
    Task<int> HaltQuotingAsync(string reason, string decidedBy);

    [Alias("ResumeQuoting")]
    Task ResumeQuotingAsync(string decidedBy);

    [Alias("AskLimitRaise")]
    Task<string?> AskLimitRaiseAsync(string limit, decimal raisedTo, string reason, string traderId, string traderName);

    [Alias("ApproveLimitRaise")]
    Task<string?> ApproveLimitRaiseAsync(Guid raiseId, string traderId, string traderName);

    [Alias("EndLimitRaise")]
    Task<string?> EndLimitRaiseAsync(Guid raiseId, string traderName);

    [Alias("DescribeDesk")]
    Task<DeskQuotingStatus> DescribeDeskAsync();

    [Orleans.Concurrency.AlwaysInterleave]
    [Alias("ReportPresence")]
    Task ReportPresenceAsync(string trader);

    [Alias("ReserveExposure")]
    Task<string?> ReserveExposureAsync(IReadOnlyList<DeskChainGreeks> trade);

    [Alias("ReleaseExposure")]
    Task ReleaseExposureAsync(IReadOnlyList<DeskChainGreeks> trade);

    [Alias("KeepExposureOfUnconfirmedTrade")]
    Task KeepExposureOfUnconfirmedTradeAsync(Guid requestId, IReadOnlyList<DeskChainGreeks> trade);

    [Alias("AcceptableExposureShare")]
    Task<decimal> AcceptableExposureShareAsync(IReadOnlyList<DeskChainGreeks> trade);

    [Alias("DescribeRiskAfter")]
    Task<RiskAfterTrade> DescribeRiskAfterAsync(string underlyingSymbol, IReadOnlyList<DeskChainGreeks> trade);

    [Orleans.Concurrency.AlwaysInterleave]
    [Alias("DescribeHoldings")]
    Task<IReadOnlyList<DeskChainGreeks>> DescribeHoldingsAsync();

    [Alias("DescribeHedgeResult")]
    Task<HedgeResultLine[]?> DescribeHedgeResultAsync(DateTimeOffset since);

    [Alias("Hedge")]
    Task<HedgeOutcome> HedgeAsync(string underlyingSymbol, string side, decimal units, string decidedBy);

    [Alias("HedgeSlice")]
    Task<HedgeOutcome> HedgeSliceAsync(Guid hedgeId, string underlyingSymbol, string side, decimal units, string decidedBy, decimal? limitPrice = null);

    [Alias("BookRestingFill")]
    Task<HedgeOutcome> BookRestingFillAsync(Guid hedgeId, string underlyingSymbol, string side, decimal units, decimal price, string decidedBy, IReadOnlyList<HedgeVenueShare>? shares = null);

    [Alias("FollowHedgeOrder")]
    Task FollowHedgeOrderAsync(Guid orderId);

    [Alias("HedgeOrders")]
    Task<IReadOnlyList<Guid>> DescribeHedgeOrdersAsync();

    [Alias("FollowParentOrder")]
    Task FollowParentOrderAsync(FollowedParentOrder order);

    [Alias("ParentOrders")]
    Task<IReadOnlyList<FollowedParentOrder>> DescribeParentOrdersAsync();

    [Orleans.Concurrency.AlwaysInterleave]
    [Alias("IsQuotingHalted")]
    Task<bool> IsQuotingHaltedAsync();

    [Orleans.Concurrency.AlwaysInterleave]
    [Alias("DescribeAutoPricingRules")]
    Task<AutoPricingRulesView> DescribeAutoPricingRulesAsync();

    [Alias("SetAutoPricingRules")]
    Task<string?> SetAutoPricingRulesAsync(AutoPricingRuleLine[] rules, string decidedBy);

    [Alias("SetClientTier")]
    Task<string?> SetClientTierAsync(string clientId, string? tier, string decidedBy);
}

[GenerateSerializer]
[Immutable]
[Alias("Quoting.BlotterChanges")]
public sealed record BlotterChanges(
    [property: Id(0)] bool IsSnapshot,
    [property: Id(1)] QuoteStreamView[] Changed,
    [property: Id(2)] Guid[] Removed);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.AutoPricingRuleLine")]
public sealed record AutoPricingRuleLine(
    [property: Id(0)] string? UnderlyingSymbol,
    [property: Id(1)] decimal MinimumQuantity,
    [property: Id(2)] int HalfSpreadInTicks,
    [property: Id(3)] int SkewInTicks,
    [property: Id(4)] int MinimumEdgeInTicks = 0,
    [property: Id(5)] double? MinimumAbsoluteDelta = null,
    [property: Id(6)] double? MaximumAbsoluteDelta = null,
    [property: Id(7)] string? ClientTier = null,
    [property: Id(8)] int MaximumInventorySkewInTicks = 0,
    [property: Id(9)] int MaximumVegaSkewInTicks = 0,
    [property: Id(10)] int EventWideningInTicks = 0);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.ClientTierLine")]
public sealed record ClientTierLine(
    [property: Id(0)] string ClientId,
    [property: Id(1)] string Tier);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.AutoPricingRulesView")]
public sealed record AutoPricingRulesView(
    [property: Id(0)] AutoPricingRuleLine[] Rules,
    [property: Id(1)] bool IsFromConfiguration,
    [property: Id(2)] string? ChangedBy,
    [property: Id(3)] DateTimeOffset? ChangedAt,
    [property: Id(4)] ClientTierLine[]? ClientTiers = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeOrderTerms")]
public sealed record HedgeOrderTerms(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] string Side,
    [property: Id(2)] decimal Units,
    [property: Id(3)] string Strategy,
    [property: Id(4)] DateTimeOffset StartsAt,
    [property: Id(5)] DateTimeOffset EndsAt,
    [property: Id(6)] decimal? LimitPrice,
    [property: Id(7)] string DecidedBy,
    [property: Id(8)] decimal ParticipationRate = 0m,
    [property: Id(9)] decimal? ShownSize = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeOrderView")]
public sealed record HedgeOrderView(
    [property: Id(0)] Guid OrderId,
    [property: Id(1)] HedgeOrderTerms? Terms,
    [property: Id(2)] string State,
    [property: Id(3)] decimal Filled,
    [property: Id(4)] decimal? AveragePrice,
    [property: Id(5)] decimal? ArrivalPrice,
    [property: Id(6)] decimal? TimeWeightedPrice,
    [property: Id(7)] IReadOnlyList<DeskHedgeLine> Slices,
    [property: Id(8)] string? Refusal,
    [property: Id(9)] string BenchmarkSource = nameof(HedgeBenchmarkSource.OwnSamples),
    [property: Id(10)] IReadOnlyList<string>? Actions = null,
    [property: Id(11)] bool FollowsVolumeProfile = false);

public enum HedgeBenchmarkSource
{
    OwnSamples,
    RecordedMarket,
}

[Alias("Quoting.IHedgeOrderGrain")]
public interface IHedgeOrderGrain : IGrainWithGuidKey
{
    [Alias("Start")]
    Task<HedgeOrderView> StartAsync(HedgeOrderTerms terms);

    [Alias("Pause")]
    Task<HedgeOrderView> PauseAsync(string decidedBy);

    [Alias("Resume")]
    Task<HedgeOrderView> ResumeAsync(string decidedBy);

    [Alias("Cancel")]
    Task<HedgeOrderView> CancelAsync(string decidedBy);

    [Alias("Describe")]
    Task<HedgeOrderView> DescribeAsync();
}

[GenerateSerializer]
[Immutable]
[Alias("Quoting.ParentOrderTerms")]
public sealed record ParentOrderTerms(
    [property: Id(0)] string ClientId,
    [property: Id(1)] Guid OptionId,
    [property: Id(2)] string UnderlyingSymbol,
    [property: Id(3)] DateOnly ExpiryDate,
    [property: Id(4)] decimal Strike,
    [property: Id(5)] string Right,
    [property: Id(6)] string Side,
    [property: Id(7)] decimal Quantity,
    [property: Id(8)] decimal QuantityStep,
    [property: Id(9)] DateTimeOffset StartsAt,
    [property: Id(10)] DateTimeOffset EndsAt,
    [property: Id(11)] decimal? LimitPrice,
    [property: Id(12)] string? ClientName = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.ParentOrderTradeLine")]
public sealed record ParentOrderTradeLine(
    [property: Id(0)] Guid RequestId,
    [property: Id(1)] decimal Quantity,
    [property: Id(2)] decimal Price,
    [property: Id(3)] DateTimeOffset At);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.ParentOrderView")]
public sealed record ParentOrderView(
    [property: Id(0)] Guid OrderId,
    [property: Id(1)] ParentOrderTerms? Terms,
    [property: Id(2)] string State,
    [property: Id(3)] decimal QuantityDone,
    [property: Id(4)] decimal? AveragePrice,
    [property: Id(5)] Guid? OpenChildRequest,
    [property: Id(6)] IReadOnlyList<ParentOrderTradeLine> Trades,
    [property: Id(7)] string? Refusal,
    [property: Id(8)] IReadOnlyList<string>? Actions = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.FollowedParentOrder")]
public sealed record FollowedParentOrder(
    [property: Id(0)] Guid OrderId,
    [property: Id(1)] string ClientId);

[Alias("Quoting.IClientParentOrderGrain")]
public interface IClientParentOrderGrain : IGrainWithGuidKey
{
    [Alias("Start")]
    Task<ParentOrderView> StartAsync(ParentOrderTerms terms);

    [Alias("Pause")]
    Task<ParentOrderView> PauseAsync(string decidedBy);

    [Alias("Resume")]
    Task<ParentOrderView> ResumeAsync(string decidedBy);

    [Alias("Stop")]
    Task<ParentOrderView> StopAsync(string decidedBy);

    [Alias("Describe")]
    Task<ParentOrderView> DescribeAsync();
}
