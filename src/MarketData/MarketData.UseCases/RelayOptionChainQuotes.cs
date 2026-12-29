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
        var relayed = book.TakeChangedChains(timeProvider.GetUtcNow(), LivenessInterval)
            .Where(chainQuotes => relayedUnderlyings.RelaysChain(chainQuotes.UnderlyingSymbol, chainQuotes.ExpiryDate))
            .ToArray();
        var refused = await PublicationRound.PublishAsync(relayed, chainQuotes => publisher.PublishAsync(chainQuotes, cancellationToken));
        return relayed.Length - refused.Count;
    }

    private async Task RecordVenueQuotesAsync(IOptionQuoteSource source, CancellationToken cancellationToken)
    {
        await foreach (var update in source.StreamQuotesAsync(cancellationToken))
        {
            book.Record(update);
        }
    }
}
