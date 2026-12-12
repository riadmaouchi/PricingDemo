using Quoting.Entities;

namespace Quoting.Grains;

public sealed class QuotingGrainOptions
{
    public const string ConfigurationSectionName = "Quoting";

    public TimeSpan StreamLifetime { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan QuoteValidity { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan MarketDataTolerance { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    public decimal MaximumQuantity { get; set; } = 1_000m;

    public decimal MaximumPremiumPerTrade { get; set; } = 5_000_000m;

    public int MaximumOpenStreamsPerClient { get; set; } = 10;

    public DeskRiskLimits RiskLimits => new(MaximumQuantity, MaximumPremiumPerTrade, MaximumOpenStreamsPerClient);

    public TimeSpan SettledStreamRetention { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan ArchivedRequestRetention { get; set; } = TimeSpan.FromDays(7);

    public TimeSpan OverdueRequestCheckInterval { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan OverdueRequestGrace { get; set; } = TimeSpan.FromSeconds(10);
}
