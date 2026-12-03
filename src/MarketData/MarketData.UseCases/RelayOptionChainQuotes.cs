using MarketData.Entities;

namespace MarketData.UseCases;

public sealed class RelayOptionChainQuotes(
    IEnumerable<IOptionQuoteSource> sources,
    IOptionChainQuotesPublisher publisher,
    IRelayedUnderlyings relayedUnderlyings,
    IRelayRoundEnd roundEnd,
    TimeProvider timeProvider)
{
    public static readonly TimeSpan LivenessInterval = TimeSpan.FromSeconds(30);

    private readonly OptionQuoteBook book = new();

    public async Task ExecuteAsync(TimeSpan publicationInterval, CancellationToken cancellationToken)
    {
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var recordings = sources.Select(source => RecordVenueQuotesAsync(source, linkedCancellation.Token)).ToArray();
        try
        {
            while (!linkedCancellation.IsCancellationRequested)
            {
                var roundStartsAt = NextRoundAt(timeProvider.GetUtcNow(), publicationInterval);
                await Task.Delay(roundStartsAt - timeProvider.GetUtcNow(), timeProvider, linkedCancellation.Token);
                await PublishChangedChainQuotesAsync(linkedCancellation.Token);
                await roundEnd.FinishRoundAsync(roundStartsAt, linkedCancellation.Token);
            }
        }
        finally
        {
            await linkedCancellation.CancelAsync();
            await Task.WhenAll(recordings).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public void Record(OptionQuoteUpdate update) => book.Record(update);

    public static DateTimeOffset NextRoundAt(DateTimeOffset now, TimeSpan interval) =>
        new(now.UtcTicks - (now.UtcTicks % interval.Ticks) + interval.Ticks, TimeSpan.Zero);

    public async Task<int> PublishChangedChainQuotesAsync(CancellationToken cancellationToken)
    {
        var published = 0;
        foreach (var chainQuotes in book.TakeChangedChains(timeProvider.GetUtcNow(), LivenessInterval))
        {
            if (!relayedUnderlyings.RelaysChain(chainQuotes.UnderlyingSymbol, chainQuotes.ExpiryDate))
            {
                continue;
            }

            if (!await publisher.PublishAsync(chainQuotes, cancellationToken))
            {
                break;
            }

            published++;
        }

        return published;
    }

    private async Task RecordVenueQuotesAsync(IOptionQuoteSource source, CancellationToken cancellationToken)
    {
        await foreach (var update in source.StreamQuotesAsync(cancellationToken))
        {
            book.Record(update);
        }
    }
}
