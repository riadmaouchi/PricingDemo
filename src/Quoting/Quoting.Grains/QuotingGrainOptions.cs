using Quoting.Entities;

namespace Quoting.Grains;

public sealed class QuotingGrainOptions
{
    public const string ConfigurationSectionName = "Quoting";

    public TimeSpan StreamLifetime { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan QuoteValidity { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan MarketDataTolerance { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    public MarkOutSchedule MarkOut { get; set; } = MarkOutSchedule.Default;

    public TimeSpan InventoryRefreshInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan TraderAbsenceTimeout { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan TraderAbsenceWarning { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan TraderPresenceCheckInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan HedgeSliceInterval { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan AwaitedHedgeRetry { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan ParentOrderChildInterval { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan StressMeasureInterval { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan ValueAtRiskMeasureInterval { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan MarketDaysRefreshInterval { get; set; } = TimeSpan.FromHours(1);

    public TimeSpan StressReadTimeout { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan StressSmileWait { get; set; } = TimeSpan.FromSeconds(1);

    public AbsenceWatch AbsenceWatch => new(TraderAbsenceTimeout, TraderAbsenceWarning);

    public decimal MaximumQuantity { get; set; } = 1_000m;

    public decimal MaximumPremiumPerTrade { get; set; } = 5_000_000m;

    public int MaximumOpenStreamsPerClient { get; set; } = 10;

    public decimal MaximumNotionalPerTrade { get; set; } = 50_000_000m;

    public decimal MaximumVegaPerVolatilityPointPerTrade { get; set; } = 100_000m;

    public decimal MaximumNetDollarDeltaPerUnderlying { get; set; } = DeskGreekLimits.Default.MaximumNetDollarDeltaPerUnderlying;

    public decimal MaximumNetVegaPerVolatilityPoint { get; set; } = DeskGreekLimits.Default.MaximumNetVegaPerVolatilityPoint;

    public decimal MaximumNetVegaPerExpiry { get; set; } = DeskGreekLimits.Default.MaximumNetVegaPerExpiry;

    public int StressHedgeOptionsPerChain { get; set; } = 40;

    public int StressHedgesProposed { get; set; } = 5;

    public decimal MaximumStressLoss { get; set; } = StressLossLimit.Default.MaximumLoss;

    public TimeSpan NearExpiryHorizon { get; set; } = NearExpiryWatch.Default.Horizon;

    public decimal NearExpiryLossToWarnAt { get; set; } = NearExpiryWatch.Default.LossToWarnAt;

    public NearExpiryWatch NearExpiryWatch => new(NearExpiryHorizon, NearExpiryLossToWarnAt);

    public StressLossLimit StressLossLimit => new(MaximumStressLoss);

    public TimeSpan TradeStressTimeout { get; set; } = TimeSpan.FromMilliseconds(500);

    public DeskGreekLimits GreekLimits => new(MaximumNetDollarDeltaPerUnderlying, MaximumNetVegaPerVolatilityPoint, MaximumNetVegaPerExpiry);

    public DeskLimits DeskLimits => new(GreekLimits, StressLossLimit);

    public DeskRiskLimits RiskLimits => new(MaximumQuantity, MaximumPremiumPerTrade, MaximumOpenStreamsPerClient, MaximumNotionalPerTrade, MaximumVegaPerVolatilityPointPerTrade);

    public TimeSpan WideningBeforeAnEvent { get; set; } = EconomicEventWindow.Default.Before;

    public TimeSpan WideningAfterAnEvent { get; set; } = EconomicEventWindow.Default.After;

    public EconomicEventWindow EventWindow => new(WideningBeforeAnEvent, WideningAfterAnEvent);

    public AutoPricingRuleSetting[] AutoPricingRules { get; set; } = [];

    public AutoPricingRules EffectiveAutoPricingRules() =>
        new([.. AutoPricingRules.Select(rule => new AutoPricingRule(string.IsNullOrWhiteSpace(rule.UnderlyingSymbol) ? null : rule.UnderlyingSymbol.Trim(), rule.MinimumQuantity, rule.HalfSpreadInTicks, rule.SkewInTicks, rule.MinimumEdgeInTicks, rule.MinimumAbsoluteDelta, rule.MaximumAbsoluteDelta, string.IsNullOrWhiteSpace(rule.ClientTier) ? null : rule.ClientTier.Trim(), rule.MaximumInventorySkewInTicks, rule.MaximumVegaSkewInTicks, rule.EventWideningInTicks))]);

    public TimeSpan SettledStreamRetention { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan ArchivedRequestRetention { get; set; } = TimeSpan.FromDays(7);

    public TimeSpan OverdueRequestCheckInterval { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan OverdueRequestGrace { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan HaltAnswerDelay { get; set; } = TimeSpan.FromSeconds(3);

    public TimeSpan HaltedPullRetry { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan UnpublishedLegsRetry { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan DecisionLogRetry { get; set; } = TimeSpan.FromSeconds(30);
}

public sealed class AutoPricingRuleSetting
{
    public string? UnderlyingSymbol { get; set; }

    public decimal MinimumQuantity { get; set; }

    public int HalfSpreadInTicks { get; set; } = 1;

    public int SkewInTicks { get; set; }

    public int MinimumEdgeInTicks { get; set; }

    public double? MinimumAbsoluteDelta { get; set; }

    public double? MaximumAbsoluteDelta { get; set; }

    public string? ClientTier { get; set; }

    public int MaximumInventorySkewInTicks { get; set; }

    public int MaximumVegaSkewInTicks { get; set; }

    public int EventWideningInTicks { get; set; }
}
