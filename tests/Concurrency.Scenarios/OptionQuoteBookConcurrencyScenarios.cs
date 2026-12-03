using MarketData.Entities;
using Microsoft.Coyote.Specifications;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(OptionQuoteBook))]
public static class OptionQuoteBookConcurrencyScenarios
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    public static async Task TickersRecordedWhileChainsArePublishedAreNeverLost()
    {
        var book = new OptionQuoteBook();
        var strikes = new[] { 55_000m, 60_000m };
        var published = new List<OptionChainQuotes>();
        var tickers = strikes.Select(strike => Task.Run(() =>
        {
            for (var tick = 1; tick <= 3; tick++)
            {
                book.Record(new OptionQuoteUpdate("BTC", new DateOnly(2026, 12, 25), "deribit", Now.AddMilliseconds(tick),
                    new ListedOptionQuote($"BTC-25DEC26-{strike}-C", strike, QuotedOptionRight.Call, tick, tick + 1, null, null)));
            }
        })).ToArray();
        var publisher = Task.Run(() =>
        {
            for (var publication = 0; publication < 3; publication++)
            {
                published.AddRange(book.TakeChangedChains());
            }
        });

        await Task.WhenAll(tickers.Append(publisher));
        published.AddRange(book.TakeChangedChains());

        var latest = published.LastOrDefault();
        Specification.Assert(latest is not null, "No chain was ever published.");
        Specification.Assert(latest!.Quotes.Count == 2 && latest.Quotes.All(quote => quote.BidPrice == 3),
            $"The last publication missed the latest ticks: {string.Join(", ", latest.Quotes.Select(quote => $"{quote.Strike}={quote.BidPrice}"))}.");
        Specification.Assert(book.TakeChangedChains().Count == 0, "A chain stayed flagged as changed after its latest quotes were published.");
    }

    public static async Task RestampsRecordedWhilePublishingForLivenessAreRepublishedWithTheirLatestStamp()
    {
        var book = new OptionQuoteBook();
        var quote = new ListedOptionQuote("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_400m, 2_450m, null, null, QuotedAt: Now);
        book.Record(new OptionQuoteUpdate("BTC", new DateOnly(2026, 12, 25), "okx", Now, quote));
        book.TakeChangedChains(Now, TimeSpan.FromSeconds(30));
        var published = new List<OptionChainQuotes>();
        var restamper = Task.Run(() =>
        {
            for (var second = 10; second <= 30; second += 10)
            {
                book.Record(new OptionQuoteUpdate("BTC", new DateOnly(2026, 12, 25), "okx", Now.AddSeconds(second), quote with { QuotedAt = Now.AddSeconds(second) }));
            }
        });
        var publisher = Task.Run(() =>
        {
            for (var second = 10; second <= 30; second += 10)
            {
                published.AddRange(book.TakeChangedChains(Now.AddSeconds(30), TimeSpan.FromSeconds(30)));
            }
        });

        await Task.WhenAll(new[] { restamper, publisher }.AsEnumerable());
        published.AddRange(book.TakeChangedChains(Now.AddSeconds(60), TimeSpan.FromSeconds(30)));

        Specification.Assert(published.Count >= 1, "A venue restamping its market was never republished for liveness.");
        Specification.Assert(published[^1].QuotedAt == Now.AddSeconds(30), $"The last liveness publication carried {published[^1].QuotedAt:O}, not the latest restamp.");
    }
}
