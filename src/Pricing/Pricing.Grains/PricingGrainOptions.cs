using Pricing.Entities;

namespace Pricing.Grains;

public sealed class PricingGrainOptions
{
    public const string ConfigurationSectionName = "Pricing";

    public TimeSpan SpotConflationInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    public TimeSpan TradedVolumeKept { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan StablecoinBasisRefreshInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan SpotHistorySamplingInterval { get; set; } = TimeSpan.FromMinutes(1);

    public string StablecoinBasisUnderlying { get; set; } = StablecoinBasis.Token;

    public TimeSpan RevaluationInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    public TimeSpan TimeDecayRevaluationInterval { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan FollowRenewalInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan VenueQuoteStalenessThreshold { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan VenueOptionQuoteStalenessThreshold { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan SpotStalenessThreshold { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan VolatilitySurfaceComparisonInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan VolatilitySurfaceSmileLifetime { get; set; } = TimeSpan.FromMinutes(2);

    public double MarksReasonThresholdInPoints { get; set; } = DeskMarksPolicy.Default.ReasonThresholdInPoints;

    public double MarksMaximumChangeInPoints { get; set; } = DeskMarksPolicy.Default.MaximumChangeInPoints;

    public TimeSpan MarksLifetime { get; set; } = DeskMarksPolicy.Default.Lifetime;

    public TimeSpan DecisionLogRetry { get; set; } = TimeSpan.FromSeconds(30);

    public DeskMarksPolicy MarksPolicy => new(MarksReasonThresholdInPoints, MarksMaximumChangeInPoints, MarksLifetime);
}
