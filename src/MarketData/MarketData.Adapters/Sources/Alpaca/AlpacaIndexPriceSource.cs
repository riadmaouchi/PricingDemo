using System.Runtime.CompilerServices;
using System.Text.Json;
using Instruments.Contracts.Products;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.Alpaca;

public sealed partial class AlpacaIndexPriceSource(
    IHttpClientFactory httpClientFactory,
    VenueSwitches venueSwitches,
    IOptions<AlpacaOptions> options,
    IRelayedUnderlyings relayedUnderlyings,
    TimeProvider timeProvider,
    MarketDataMetrics metrics,
    ILogger<AlpacaIndexPriceSource> logger) : IUnderlyingPriceSource
{
    private const decimal StrikeRangeAroundTheIndex = 0.01m;
    private readonly Dictionary<string, decimal> latestLevels = [with(StringComparer.Ordinal)];

    public async IAsyncEnumerable<UnderlyingPriceQuote> StreamQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(options.Value.IndexPollingInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            if (!await venueSwitches.IsVenueEnabledAsync(AlpacaOptionChains.VenueName, cancellationToken))
            {
                continue;
            }

            foreach (var underlyingSymbol in relayedUnderlyings.CurrentSpotUnderlyings().Where(symbol => OptionProducts.Of(symbol).IsOpenAt(timeProvider.GetUtcNow())))
            {
                if (await TryReadLevelAsync(underlyingSymbol, cancellationToken) is { } level)
                {
                    metrics.RecordVenueQuote(AlpacaOptionChains.VenueName, underlyingSymbol);
                    yield return new UnderlyingPriceQuote(underlyingSymbol, (double)level.Price, level.QuotedAt, AlpacaOptionChains.VenueName);
                }
            }
        }
    }

    private async Task<ParityImpliedLevel?> TryReadLevelAsync(string underlyingSymbol, CancellationToken cancellationToken)
    {
        var expiry = OptionProducts.Of(underlyingSymbol).FirstTradingDayAfter(DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime));
        StrikeWindow? window = latestLevels.TryGetValue(underlyingSymbol, out var latest) ? StrikeWindow.Around(latest, StrikeRangeAroundTheIndex) : null;
        try
        {
            var chain = await AlpacaOptionChains.ReadAsync(httpClientFactory.CreateClient(AlpacaOptionChains.VenueName), underlyingSymbol, expiry, window, cancellationToken);
            if (ParityImpliedLevel.Of(chain) is not { } level)
            {
                latestLevels.Remove(underlyingSymbol);
                return null;
            }

            latestLevels[underlyingSymbol] = level.Price;
            return level;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            metrics.RecordVenueQuoteUnavailable(AlpacaOptionChains.VenueName);
            LogIndexUnavailable(exception, underlyingSymbol);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The level of {UnderlyingSymbol} could not be read from the Alpaca option quotes")]
    private partial void LogIndexUnavailable(Exception exception, string underlyingSymbol);
}
