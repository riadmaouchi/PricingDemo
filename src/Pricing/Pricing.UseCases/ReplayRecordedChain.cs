using Pricing.Entities;

namespace Pricing.UseCases;

public interface IRecordedChainMarkets
{
    Task<RecordedChainMarket> ReadAsync(OptionChainKey chainKey, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);
}

public sealed class ReplayRecordedChain(
    IPastOptionChainCatalog chainCatalog,
    IUnderlyingPricingParametersCatalog pricingParametersCatalog,
    IRecordedChainMarkets recordedMarkets,
    ReplayCadence cadence)
{
    public static readonly TimeSpan LongestPeriod = TimeSpan.FromHours(1);

    public async Task<IEnumerable<OptionChainPricingSheet>?> ExecuteAsync(OptionChainKey chainKey, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(before, from);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(before - from, LongestPeriod);
        var warmUpStart = from - cadence.VenueOptionQuoteStaleness;
        var findingChain = chainCatalog.FindChainListedAtAsync(chainKey, from, cancellationToken);
        var findingParameters = pricingParametersCatalog.FindCurrentAsync(chainKey.UnderlyingSymbol, cancellationToken);
        var readingMarket = recordedMarkets.ReadAsync(chainKey, warmUpStart, before, cancellationToken);
        await Task.WhenAll(findingChain, findingParameters, readingMarket);
        if (await findingChain is not { } chain || await findingParameters is not { } parameters)
        {
            return null;
        }

        return new OptionChainReplay(chain, parameters, cadence)
            .Replay(await readingMarket, warmUpStart, before)
            .Where(sheet => sheet.LatestTheoreticalValues?.ValuedAt >= from);
    }
}
