using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public interface IOptionChainUpstream
{
    IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(string optionChainKey, CancellationToken cancellationToken);
}
