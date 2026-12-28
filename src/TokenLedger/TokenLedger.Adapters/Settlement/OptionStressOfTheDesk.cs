using Microsoft.Extensions.Logging;
using Pricing.Contracts;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed partial class OptionStressOfTheDesk(IGrainFactory grains, TimeProvider timeProvider, ILogger<OptionStressOfTheDesk> logger) : IOptionStress
{
    public static readonly TimeSpan ReadingTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan SmileWait = TimeSpan.FromSeconds(1);

    private const string VolatilityFromTheCalibration = "Parameters";

    private static readonly IReadOnlyDictionary<Guid, StressedOption> NotValued = new Dictionary<Guid, StressedOption>();

    private static readonly MarketMoveLine[] Moves = [.. MarginMoves.All.Select(move => new MarketMoveLine(move.SpotInPercent, move.VolatilityInPoints))];

    public async Task<IReadOnlyDictionary<Guid, StressedOption>> ValueAsync(Expiry expiry, IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken)
    {
        Guid[] valued = [.. optionIds];
        var chain = grains.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(expiry.UnderlyingSymbol, expiry.Date));
        var openedAt = timeProvider.GetTimestamp();
        using var timeout = new CancellationTokenSource(ReadingTimeout, timeProvider);
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        try
        {
            await foreach (var update in chain.WatchOptionsAsync(valued, reading.Token))
            {
                if (update is { IsSpotStale: false, IsExpired: false }
                    && (update.VolatilitySource != VolatilityFromTheCalibration || timeProvider.GetElapsedTime(openedAt) >= SmileWait))
                {
                    var values = await chain.ValueUnderStressAsync(valued, Moves);
                    return values.ToDictionary(value => value.OptionId, value => new StressedOption(value.TheoreticalValue, value.ValuesAfterEachMove));
                }
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogChainNotValued(exception, expiry.UnderlyingSymbol, expiry.Date);
        }

        return NotValued;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The options {UnderlyingSymbol} {ExpiryDate} could not be valued, the margin of who sold them is not measured")]
    private partial void LogChainNotValued(Exception exception, string underlyingSymbol, DateOnly expiryDate);
}

public sealed class NoOptionStress : IOptionStress
{
    public Task<IReadOnlyDictionary<Guid, StressedOption>> ValueAsync(Expiry expiry, IReadOnlyCollection<Guid> optionIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, StressedOption>>(new Dictionary<Guid, StressedOption>());
}
