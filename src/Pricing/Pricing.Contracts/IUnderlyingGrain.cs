using Orleans.Concurrency;

namespace Pricing.Contracts;

[Alias("Pricing.IUnderlyingGrain")]
public interface IUnderlyingGrain : IGrainWithStringKey
{
    [Alias("QuoteVenueSpot")]
    Task QuoteVenueSpotAsync(string venue, double price, DateTimeOffset quotedAt);

    [Alias("RecordVenueTradedSecond")]
    Task RecordVenueTradedSecondAsync(TradedSecondReading second);

    [Alias("DescribeTradedVolume")]
    Task<TradedSecondReading[]> DescribeTradedVolumeAsync(DateTimeOffset since);

    [Alias("ApplyPricingParameters")]
    Task ApplyPricingParametersAsync(UnderlyingPricingParametersUpdate pricingParameters);

    [Alias("QuoteOptionChainMarket")]
    Task QuoteOptionChainMarketAsync(DateOnly expiryDate, OptionChainMarketQuotes marketQuotes);

    [Alias("FollowOptionChain")]
    Task FollowOptionChainAsync(DateOnly expiryDate);

    [Alias("UnfollowOptionChain")]
    Task UnfollowOptionChainAsync(DateOnly expiryDate);

    [Alias("KeepFollowingOptionChain")]
    Task KeepFollowingOptionChainAsync(DateOnly expiryDate);

    [OneWay]
    [Alias("ReportChainSmile")]
    Task ReportChainSmileAsync(DateOnly expiryDate, ChainSmileReport smile);

    [Alias("DescribeVenues")]
    Task<VenueHealthLine[]> DescribeVenuesAsync();

    [Alias("DescribeCompositeSpot")]
    Task<CompositeSpotReading?> DescribeCompositeSpotAsync();

    [Alias("DescribeCompositeSpotWithin")]
    Task<CompositeSpotReading?> DescribeCompositeSpotWithinAsync(TimeSpan oldestVenueQuote);

    [Alias("DescribeSpotHistory")]
    Task<SpotHistoryReading> DescribeSpotHistoryAsync();

    [Alias("DescribeForwardCurve")]
    Task<ForwardCurvePoint[]> DescribeForwardCurveAsync();

    [Alias("DescribeVolatilitySurface")]
    Task<VolatilitySurfaceReading?> DescribeVolatilitySurfaceAsync();

    [Alias("VolatilitiesOnTheSurface")]
    Task<SurfaceVolatilityPoint[]> VolatilitiesOnTheSurfaceAsync(DateOnly expiryDate, double[] strikesOverForward);

    [Alias("ValueUnlistedOption")]
    Task<UnlistedOptionReading> ValueUnlistedOptionAsync(DateOnly expiryDate, double strike, OptionRightCode right);

    [Alias("ValueUnlistedOptionAtVolatility")]
    Task<UnlistedOptionReading> ValueUnlistedOptionAtVolatilityAsync(DateOnly expiryDate, double strike, OptionRightCode right, double volatility);
}
