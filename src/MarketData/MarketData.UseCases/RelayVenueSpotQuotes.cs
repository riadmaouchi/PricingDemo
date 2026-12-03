using MarketData.Entities;

namespace MarketData.UseCases;

public sealed class RelayVenueSpotQuotes(IEnumerable<IUnderlyingPriceSource> venueSources, IVenueSpotPublisher publisher, TimeProvider timeProvider)
{
    private readonly VenueSpotBook book = new();

    public async Task ExecuteAsync(TimeSpan publicationInterval, CancellationToken cancellationToken)
    {
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var recordings = venueSources.Select(source => RecordVenueQuotesAsync(source, linkedCancellation.Token)).ToArray();
        try
        {
            using var timer = new PeriodicTimer(publicationInterval, timeProvider);
            while (await timer.WaitForNextTickAsync(linkedCancellation.Token))
            {
                await PublishChangedVenueQuotesAsync(linkedCancellation.Token);
            }
        }
        finally
        {
            await linkedCancellation.CancelAsync();
            await Task.WhenAll(recordings).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public void Record(UnderlyingPriceQuote venueQuote) => book.Record(venueQuote);

    public async Task<int> PublishChangedVenueQuotesAsync(CancellationToken cancellationToken)
    {
        var published = 0;
        foreach (var venueQuote in book.TakeChangedQuotes())
        {
            if (!await publisher.PublishAsync(venueQuote, cancellationToken))
            {
                break;
            }

            published++;
        }

        return published;
    }

    private async Task RecordVenueQuotesAsync(IUnderlyingPriceSource source, CancellationToken cancellationToken)
    {
        await foreach (var venueQuote in source.StreamQuotesAsync(cancellationToken))
        {
            book.Record(venueQuote);
        }
    }
}
