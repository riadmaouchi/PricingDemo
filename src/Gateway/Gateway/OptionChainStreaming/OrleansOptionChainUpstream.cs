using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public sealed class OrleansOptionChainUpstream(IClusterClient clusterClient) : IOptionChainUpstream
{
    public IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(string optionChainKey, CancellationToken cancellationToken) =>
        clusterClient.GetGrain<IOptionChainGrain>(optionChainKey).WatchTheoreticalValuesAsync(cancellationToken);
}
