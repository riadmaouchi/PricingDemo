using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public interface IUnderlyingVenues
{
    Task<VenueHealthLine[]> DescribeAsync(string underlyingSymbol);
}

public sealed class OrleansUnderlyingVenues(IClusterClient clusterClient) : IUnderlyingVenues
{
    public Task<VenueHealthLine[]> DescribeAsync(string underlyingSymbol) =>
        clusterClient.GetGrain<IUnderlyingGrain>(underlyingSymbol.Trim().ToUpperInvariant()).DescribeVenuesAsync();
}
