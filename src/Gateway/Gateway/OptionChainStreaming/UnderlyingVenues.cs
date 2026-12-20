using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public interface IUnderlyingVenues
{
    Task<VenueHealthLine[]> DescribeAsync(string underlyingSymbol);

    Task<SpotHistoryReading> DescribeSpotHistoryAsync(string underlyingSymbol);
}

public sealed class OrleansUnderlyingVenues(IClusterClient clusterClient) : IUnderlyingVenues
{
    public Task<VenueHealthLine[]> DescribeAsync(string underlyingSymbol) =>
        UnderlyingOf(underlyingSymbol).DescribeVenuesAsync();

    public Task<SpotHistoryReading> DescribeSpotHistoryAsync(string underlyingSymbol) =>
        UnderlyingOf(underlyingSymbol).DescribeSpotHistoryAsync();

    private IUnderlyingGrain UnderlyingOf(string underlyingSymbol) =>
        clusterClient.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant());
}
