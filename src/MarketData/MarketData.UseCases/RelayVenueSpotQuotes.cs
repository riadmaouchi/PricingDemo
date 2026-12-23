using MarketData.Entities;

namespace MarketData.UseCases;

public sealed class RelayVenueSpotQuotes(
    IEnumerable<IUnderlyingPriceSource> venueSources,
    IVenueSpotPublisher publisher,
    IVenueTradedVolumePublisher tradedVolumePublisher,
    TimeProvider timeProvider)
{
    public const int MostTradedSecondsWaiting = 10_000;

    private readonly VenueSpotBook book = new();
    private readonly TradedVolumeBook tradedVolume = new();
    private readonly List<TradedSecond> tradedSecondsWaiting = [];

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
                await PublishFinishedTradedSecondsAsync(linkedCancellation.Token);
            }
        }
        finally
        {
            await linkedCancellation.CancelAsync();
            await Task.WhenAll(recordings).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public void Record(UnderlyingPriceQuote venueQuote)
    {
        if (!venueQuote.IsTradeOnly)
        {
            book.Record(venueQuote);
        }

        tradedVolume.Record(venueQuote);
    }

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

    public async Task<int> PublishFinishedTradedSecondsAsync(CancellationToken cancellationToken)
    {
        tradedSecondsWaiting.AddRange(tradedVolume.TakeFinishedSeconds(timeProvider.GetUtcNow()));
        if (tradedSecondsWaiting.Count > MostTradedSecondsWaiting)
        {
            tradedSecondsWaiting.RemoveRange(0, tradedSecondsWaiting.Count - MostTradedSecondsWaiting);
        }

        var published = 0;
        while (published < tradedSecondsWaiting.Count && await tradedVolumePublisher.PublishAsync(tradedSecondsWaiting[published], cancellationToken))
        {
            published++;
        }

        tradedSecondsWaiting.RemoveRange(0, published);
        return published;
    }

    private async Task RecordVenueQuotesAsync(IUnderlyingPriceSource source, CancellationToken cancellationToken)
    {
        await foreach (var venueQuote in source.StreamQuotesAsync(cancellationToken))
        {
            Record(venueQuote);
        }
    }
}
