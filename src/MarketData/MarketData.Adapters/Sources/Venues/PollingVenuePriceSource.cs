using System.Runtime.CompilerServices;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.Venues;

public sealed partial class PollingVenuePriceSource(
    IVenuePriceReader reader,
    IHttpClientFactory httpClientFactory,
    VenueSwitches venueSwitches,
    IOptions<VenuePollingOptions> pollingOptions,
    IRelayedUnderlyings relayedUnderlyings,
    TimeProvider timeProvider,
    MarketDataMetrics metrics,
    ILogger<PollingVenuePriceSource> logger) : IUnderlyingPriceSource
{
    public async IAsyncEnumerable<UnderlyingPriceQuote> StreamQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var httpClient = httpClientFactory.CreateClient(reader.VenueName);
        httpClient.BaseAddress = reader.BaseAddress;
        using var timer = new PeriodicTimer(pollingOptions.Value.PollingInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            if (!await venueSwitches.IsVenueEnabledAsync(reader.VenueName, cancellationToken))
            {
                continue;
            }

            foreach (var underlyingSymbol in relayedUnderlyings.CurrentSpotUnderlyings())
            {
                if (await TryReadLastPriceAsync(httpClient, underlyingSymbol, cancellationToken) is { } price)
                {
                    metrics.RecordVenueQuote(reader.VenueName, underlyingSymbol);
                    yield return new UnderlyingPriceQuote(underlyingSymbol, price, timeProvider.GetUtcNow(), reader.VenueName);
                }
            }
        }
    }

    private async Task<double?> TryReadLastPriceAsync(HttpClient httpClient, string underlyingSymbol, CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadLastPriceAsync(httpClient, underlyingSymbol, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            metrics.RecordVenueQuoteUnavailable(reader.VenueName);
            LogVenueQuoteUnavailable(exception, reader.VenueName, underlyingSymbol);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Quote of {UnderlyingSymbol} unavailable on {Venue}")]
    private partial void LogVenueQuoteUnavailable(Exception exception, string venue, string underlyingSymbol);
}
