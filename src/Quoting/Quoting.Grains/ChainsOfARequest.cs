using Microsoft.Extensions.Logging;
using Pricing.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed partial class ChainsOfARequest(IGrainFactory grains, TimeSpan stressTimeout, TimeProvider timeProvider, ILogger logger)
{
    private static readonly TimeSpan MarkOutReadTimeout = TimeSpan.FromSeconds(2);

    public IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchLegsAsync(QuoteStream request, string chainKey, CancellationToken cancellationToken) =>
        grains.GetGrain<IOptionChainGrain>(chainKey).WatchOptionsAsync(LegsOn(request, chainKey), cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, double[]>> ChangesPerUnitUnderStressAsync(QuoteStream request, ClientSide side)
    {
        var changesPerUnit = new Dictionary<Guid, double[]>();
        foreach (var chain in request.DeskHoldingsOf(side, request.Quantity))
        {
            Guid[] optionIds = [.. chain.Units.Where(unit => !unit.IsTheUnderlying).Select(unit => unit.InstrumentId)];
            if (optionIds.Length == 0)
            {
                continue;
            }

            try
            {
                var values = await grains.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(chain.UnderlyingSymbol, chain.ExpiryDate))
                    .ValueUnderStressAsync(optionIds, QuoteStreamMapping.StressMoves)
                    .WaitAsync(stressTimeout, timeProvider, CancellationToken.None);
                foreach (var option in values)
                {
                    changesPerUnit[option.OptionId] = [.. option.ValuesAfterEachMove.Select(value => value - option.TheoreticalValue)];
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogTradeNotRevalued(exception, request.RequestId, chain.UnderlyingSymbol, chain.ExpiryDate);
            }
        }

        return changesPerUnit;
    }

    public async Task<IReadOnlyList<ShiftedTheoreticalValue>?> ExactlyShiftedAsync(string chainKey, IReadOnlyList<Guid> optionIds, double volatilityPoints)
    {
        try
        {
            return await grains.GetGrain<IOptionChainGrain>(chainKey).ValueWithVolatilityShiftAsync(optionIds, volatilityPoints);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogExactShiftUnavailable(exception, chainKey);
            return null;
        }
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>?> MidsOfTheLegsAsync(QuoteStream traded, TimeSpan horizon)
    {
        var legMids = new Dictionary<Guid, decimal>();
        foreach (var chain in traded.Strategy.ChainsOfItsLegs())
        {
            using var reading = new CancellationTokenSource(MarkOutReadTimeout, timeProvider);
            try
            {
                await using var updates = WatchLegsAsync(traded, OptionChainGrainKey.For(chain.UnderlyingSymbol, chain.ExpiryDate), reading.Token).GetAsyncEnumerator(reading.Token);
                if (await updates.MoveNextAsync())
                {
                    var update = updates.Current;
                    foreach (var leg in traded.Strategy.Legs)
                    {
                        if (LineOf(update, leg.Option.OptionId) is { } line && MarkOut.MidOf(line.ToPricingInputs(update)) is { } mid)
                        {
                            legMids[leg.Option.OptionId] = mid;
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException || reading.IsCancellationRequested)
            {
                LogMarkOutUnread(exception, traded.RequestId, (long)horizon.TotalMilliseconds);
                return null;
            }
        }

        return legMids;
    }

    public static OptionTheoreticalValueLine? LineOf(OptionChainTheoreticalValuesUpdate update, Guid optionId) =>
        update.Values.IndexOf(optionId) is var index and >= 0 ? update.Values.LineAt(index) : null;

    private static Guid[] LegsOn(QuoteStream request, string chainKey) =>
        [.. request.Strategy.Legs
            .Select(leg => leg.Option)
            .Where(option => OptionChainGrainKey.For(option.UnderlyingSymbol, option.ExpiryDate) == chainKey)
            .Select(option => option.OptionId)];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request {RequestId}: the options on {Underlying} {Expiry} could not be revalued under stress; their loss is estimated from their greeks")]
    private partial void LogTradeNotRevalued(Exception exception, Guid requestId, string underlying, DateOnly expiry);

    [LoggerMessage(Level = LogLevel.Information, Message = "Market of {RequestId} not read for its {HorizonInMilliseconds} ms mark-out; next refresh tries again")]
    private partial void LogMarkOutUnread(Exception exception, Guid requestId, long horizonInMilliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The engine could not value the shifted volatility of {ChainKey}; the request keeps the first order shift through vega")]
    private partial void LogExactShiftUnavailable(Exception exception, string chainKey);
}
