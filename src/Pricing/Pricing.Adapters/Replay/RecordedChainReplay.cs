using Pricing.Contracts;
using Pricing.Entities;
using Pricing.Grains;
using Pricing.UseCases;

namespace Pricing.Adapters.Replay;

public sealed class RecordedChainReplay(ReplayRecordedChain replayRecordedChain) : IRecordedChainReplay
{
    public static ReplayCadence CadenceOf(PricingGrainOptions live) =>
        new(
            live.RevaluationInterval,
            live.TimeDecayRevaluationInterval,
            live.StablecoinBasisRefreshInterval,
            live.VenueQuoteStalenessThreshold,
            live.SpotStalenessThreshold,
            live.VenueOptionQuoteStalenessThreshold);

    public async Task<IEnumerable<OptionChainTheoreticalValuesUpdate>?> ReplayAsync(string underlyingSymbol, DateOnly expiryDate, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        try
        {
            var sheets = await replayRecordedChain.ExecuteAsync(new OptionChainKey(underlyingSymbol, expiryDate), from, before, cancellationToken);
            return sheets?.Select(sheet => sheet.ToUpdate(sheet.LatestTheoreticalValues!));
        }
        catch (PricingReferenceDataUnavailableException unavailable)
        {
            throw new ReferenceDataUnavailableException(unavailable.Message, unavailable);
        }
    }
}
