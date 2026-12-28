using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Adapters;

public sealed class LiveQuotingOptions
{
    public const string ConfigurationSectionName = "Quoting";

    public TimeSpan StreamLifetime { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan QuoteValidity { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    public TimeSpan MarketDataTolerance { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan InventoryRefreshInterval { get; set; } = TimeSpan.FromSeconds(5);

    public decimal MaximumQuantity { get; set; } = DeskRiskLimits.Default.MaximumQuantity;

    public decimal MaximumPremiumPerTrade { get; set; } = DeskRiskLimits.Default.MaximumPremiumPerTrade;

    public int MaximumOpenStreamsPerClient { get; set; } = DeskRiskLimits.Default.MaximumOpenStreamsPerClient;

    public decimal MaximumNotionalPerTrade { get; set; } = DeskRiskLimits.Default.MaximumNotionalPerTrade;

    public decimal MaximumVegaPerVolatilityPointPerTrade { get; set; } = DeskRiskLimits.Default.MaximumVegaPerVolatilityPointPerTrade;

    public decimal MaximumNetDollarDeltaPerUnderlying { get; set; } = DeskGreekLimits.Default.MaximumNetDollarDeltaPerUnderlying;

    public decimal MaximumNetVegaPerVolatilityPoint { get; set; } = DeskGreekLimits.Default.MaximumNetVegaPerVolatilityPoint;

    public decimal MaximumNetVegaPerExpiry { get; set; } = DeskGreekLimits.Default.MaximumNetVegaPerExpiry;

    public LiveQuoting ToLiveQuoting() =>
        new(
            StreamLifetime,
            QuoteValidity,
            RefreshInterval,
            MarketDataTolerance,
            InventoryRefreshInterval,
            new DeskRiskLimits(MaximumQuantity, MaximumPremiumPerTrade, MaximumOpenStreamsPerClient, MaximumNotionalPerTrade, MaximumVegaPerVolatilityPointPerTrade),
            new DeskGreekLimits(MaximumNetDollarDeltaPerUnderlying, MaximumNetVegaPerVolatilityPoint, MaximumNetVegaPerExpiry));
}
