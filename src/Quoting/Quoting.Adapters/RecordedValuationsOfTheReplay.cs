using Microsoft.Extensions.Logging;
using Pricing.Contracts;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Adapters;

public sealed partial class RecordedValuationsOfTheReplay(IRecordedChainReplay? replay, ILogger<RecordedValuationsOfTheReplay> logger) : IRecordedValuations
{
    public static readonly TimeSpan LongestMarketInMemory = TimeSpan.FromMinutes(10);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>>?> OfOptionsAsync(
        string underlyingSymbol,
        DateOnly expiryDate,
        IReadOnlySet<Guid> optionIds,
        ReplayedPeriod period,
        CancellationToken cancellationToken)
    {
        if (replay is null)
        {
            return null;
        }

        var pricedByOption = optionIds.ToDictionary(optionId => optionId, _ => new List<PricedInstant>());
        try
        {
            foreach (var part in period.SplitInto(LongestMarketInMemory))
            {
                foreach (var update in await replay.ReplayAsync(underlyingSymbol, expiryDate, part.From, part.Before, cancellationToken) ?? [])
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Keep(update, pricedByOption);
                }
            }
        }
        catch (ReferenceDataUnavailableException unavailable)
        {
            LogUnavailable(underlyingSymbol, expiryDate, unavailable.Message);
            return null;
        }

        return pricedByOption.ToDictionary(option => option.Key, option => (IReadOnlyList<PricedInstant>)option.Value);
    }

    private static void Keep(OptionChainTheoreticalValuesUpdate update, Dictionary<Guid, List<PricedInstant>> pricedByOption)
    {
        foreach (var (optionId, priced) in pricedByOption)
        {
            if (update.Values.IndexOf(optionId) is var index and >= 0)
            {
                priced.Add(new PricedInstant(update.ValuedAt, update.Values.LineAt(index).ToPricingInputs(update)));
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The recorded chain {Underlying} {Expiry} could not be valued again: {Reason}")]
    private partial void LogUnavailable(string underlying, DateOnly expiry, string reason);
}
