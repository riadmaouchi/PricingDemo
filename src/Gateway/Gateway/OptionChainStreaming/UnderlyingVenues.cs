using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public interface IUnderlyingVenues
{
    Task<VenueHealthLine[]> DescribeAsync(string underlyingSymbol);

    Task<VolatilitySurfaceReading?> DescribeVolatilitySurfaceAsync(string underlyingSymbol);

    Task<SpotHistoryReading> DescribeSpotHistoryAsync(string underlyingSymbol);

    Task<StablecoinPegReading[]> DescribeStablecoinPegsAsync();
}

public sealed class OrleansUnderlyingVenues(IClusterClient clusterClient) : IUnderlyingVenues
{
    public Task<VenueHealthLine[]> DescribeAsync(string underlyingSymbol) =>
        UnderlyingOf(underlyingSymbol).DescribeVenuesAsync();

    public Task<SpotHistoryReading> DescribeSpotHistoryAsync(string underlyingSymbol) =>
        UnderlyingOf(underlyingSymbol).DescribeSpotHistoryAsync();

    public Task<VolatilitySurfaceReading?> DescribeVolatilitySurfaceAsync(string underlyingSymbol) =>
        UnderlyingOf(underlyingSymbol).DescribeVolatilitySurfaceAsync();

    public Task<StablecoinPegReading[]> DescribeStablecoinPegsAsync() =>
        clusterClient.GetGrain<IStablecoinPegsGrain>(IStablecoinPegsGrain.Key).DescribePegsAsync();

    private IUnderlyingGrain UnderlyingOf(string underlyingSymbol) =>
        clusterClient.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant());
}
