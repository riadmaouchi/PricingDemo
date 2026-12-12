namespace Pricing.Grains;

public sealed class PricingGrainOptions
{
    public const string ConfigurationSectionName = "Pricing";

    public TimeSpan SpotConflationInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    public TimeSpan RevaluationInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    public TimeSpan TimeDecayRevaluationInterval { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan FollowRenewalInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan VenueQuoteStalenessThreshold { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan VenueOptionQuoteStalenessThreshold { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan SpotStalenessThreshold { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan VolatilitySurfaceComparisonInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan VolatilitySurfaceSmileLifetime { get; set; } = TimeSpan.FromMinutes(2);
}
