using System.Runtime.CompilerServices;
using System.Text.Json;
using MarketData.Entities;
using MarketData.UseCases;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketData.Adapters.Sources.OptionQuotes;

public sealed partial class PollingOptionQuoteSource(
    IVenueOptionQuoteSnapshot snapshot,
    IHttpClientFactory httpClientFactory,
    VenueSwitches venueSwitches,
    IOptions<OptionQuoteSourceOptions> sourceOptions,
    IRelayedUnderlyings relayedUnderlyings,
    TimeProvider timeProvider,
    MarketDataMetrics metrics,
    ILogger<PollingOptionQuoteSource> logger) : IOptionQuoteSource
{
    public string Venue => snapshot.Venue;

    public async IAsyncEnumerable<OptionQuoteUpdate> StreamQuotesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(snapshot.OwnPollingInterval ?? sourceOptions.Value.PollingInterval, timeProvider);
        do
        {
            foreach (var update in await ReadQuotesAsync(relayedUnderlyings.CurrentOptionUnderlyings(), cancellationToken))
            {
                metrics.RecordVenueQuote(Venue, update.UnderlyingSymbol);
                yield return update;
            }
        }
        while (await timer.WaitForNextTickAsync(cancellationToken));
    }

    private async Task<IReadOnlyList<OptionQuoteUpdate>> ReadQuotesAsync(IReadOnlyList<string> underlyings, CancellationToken cancellationToken)
    {
        if (!await venueSwitches.IsVenueEnabledAsync(Venue, cancellationToken))
        {
            return [];
        }

        try
        {
            return await snapshot.ReadAsync(httpClientFactory.CreateClient(Venue), underlyings, timeProvider.GetUtcNow(), cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or InvalidOperationException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogVenueUnavailable(exception, Venue);
            metrics.RecordVenueQuoteUnavailable(Venue);
            return [];
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Option quotes of {Venue} unavailable on this poll")]
    private partial void LogVenueUnavailable(Exception exception, string venue);
}
