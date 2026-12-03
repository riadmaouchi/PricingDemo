using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using MarketData.Entities;

namespace MarketData.Tests;

public sealed record QuoteArrivals(OptionQuoteUpdate[] Published, OptionQuoteUpdate[] Received, bool[] TakeAfter);

public sealed record OneConnection(OptionQuoteUpdate[] InArrivalOrder);

public static class QuoteArrivalsArbitrary
{
    public static Arbitrary<OneConnection> Connections() =>
        (from count in Gen.Choose(1, 40)
         from symbols in Gen.Choose(0, 3).ArrayOf(count)
         from bids in Gen.Choose(1, 500).ArrayOf(count)
         from steps in Gen.Choose(0, 2).ArrayOf(count)
         select new OneConnection(
         [
             .. symbols.Select((symbol, index) =>
             {
                 var quotedAt = Origin.AddMilliseconds(steps.Take(index + 1).Sum());
                 return new OptionQuoteUpdate(
                     "BTC",
                     Christmas,
                     "deribit",
                     quotedAt,
                     new ListedOptionQuote($"BTC-{60_000 + (symbol * 1_000)}-C", 60_000 + (symbol * 1_000), QuotedOptionRight.Call, bids[index], bids[index] + 5, null, 0.55, QuotedAt: quotedAt));
             }),
         ]))
        .ToArbitrary();

    private static readonly DateTimeOffset Origin = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    public static Arbitrary<QuoteArrivals> Arrivals() =>
        (from count in Gen.Choose(1, 40)
         from symbols in Gen.Choose(0, 5).ArrayOf(count)
         from bids in Gen.Choose(1, 500).ArrayOf(count)
         from expiries in Gen.Choose(0, 1).ArrayOf(count)
         let published = symbols
             .Select((symbol, index) => new OptionQuoteUpdate(
                 "BTC",
                 Christmas.AddDays(7 * expiries[index]),
                 "deribit",
                 Origin.AddMilliseconds(index * 5),
                 new ListedOptionQuote($"BTC-{expiries[index]}-{60_000 + (symbol * 1_000)}-C", 60_000 + (symbol * 1_000), QuotedOptionRight.Call, bids[index], bids[index] + 5, null, 0.55, QuotedAt: Origin.AddMilliseconds(index * 5))))
             .ToArray()
         from duplicatedBy in Gen.Choose(1, 2).ArrayOf(count)
         from keys in Gen.Choose(0, int.MaxValue).ArrayOf(count * 2)
         let received = published
             .SelectMany((update, index) => Enumerable.Repeat(update, duplicatedBy[index]))
             .Select((update, index) => (update, key: keys[index % keys.Length] ^ index))
             .OrderBy(entry => entry.key)
             .Select(entry => entry.update)
             .ToArray()
         from takeAfter in Gen.Elements(true, false, false).ArrayOf(received.Length)
         select new QuoteArrivals(published, received, takeAfter))
        .ToArbitrary();
}

public sealed class OptionQuoteBookProperties
{
    private static Dictionary<string, ListedOptionQuote> NewestBySymbol(IEnumerable<OptionQuoteUpdate> updates) =>
        updates.GroupBy(update => update.Quote.VenueSymbol).ToDictionary(symbol => symbol.Key, symbol => MarketOf(symbol.MaxBy(update => update.QuotedAt)!.Quote));

    private static ListedOptionQuote MarketOf(ListedOptionQuote quote) => quote with { QuotedAt = null };

    [Property(Arbitrary = [typeof(QuoteArrivalsArbitrary)], MaxTest = 500)]
    public void The_book_ends_on_the_newest_quote_of_every_option_whatever_the_order_duplicates_and_publications(QuoteArrivals arrivals)
    {
        var book = new OptionQuoteBook();
        var published = new Dictionary<string, ListedOptionQuote>();
        for (var index = 0; index < arrivals.Received.Length; index++)
        {
            book.Record(arrivals.Received[index]);
            if (arrivals.TakeAfter[index])
            {
                Remember(book.TakeChangedChains(), published);
            }
        }

        Remember(book.TakeChangedChains(), published);

        published.ToDictionary(quote => quote.Key, quote => MarketOf(quote.Value)).ShouldBe(NewestBySymbol(arrivals.Published), ignoreOrder: true);
    }

    [Property(Arbitrary = [typeof(QuoteArrivalsArbitrary)], MaxTest = 500)]
    public void A_published_option_never_goes_back_in_time(QuoteArrivals arrivals)
    {
        var book = new OptionQuoteBook();
        var lastPublished = new Dictionary<string, DateTimeOffset>();
        for (var index = 0; index < arrivals.Received.Length; index++)
        {
            book.Record(arrivals.Received[index]);
            if (!arrivals.TakeAfter[index] && index < arrivals.Received.Length - 1)
            {
                continue;
            }

            foreach (var quote in book.TakeChangedChains().SelectMany(chain => chain.Quotes))
            {
                if (lastPublished.TryGetValue(quote.VenueSymbol, out var previous))
                {
                    quote.QuotedAt!.Value.ShouldBeGreaterThanOrEqualTo(previous);
                }

                lastPublished[quote.VenueSymbol] = quote.QuotedAt!.Value;
            }
        }
    }

    [Property(Arbitrary = [typeof(QuoteArrivalsArbitrary)], MaxTest = 500)]
    public void On_one_connection_the_last_update_received_wins_even_within_the_same_millisecond(OneConnection connection)
    {
        var book = new OptionQuoteBook();
        foreach (var update in connection.InArrivalOrder)
        {
            book.Record(update);
        }

        var lastReceived = connection.InArrivalOrder.GroupBy(update => update.Quote.VenueSymbol).ToDictionary(symbol => symbol.Key, symbol => symbol.Last());
        var published = book.TakeChangedChains().SelectMany(chain => chain.Quotes).ToDictionary(quote => quote.VenueSymbol);

        published.ToDictionary(quote => quote.Key, quote => MarketOf(quote.Value)).ShouldBe(lastReceived.ToDictionary(last => last.Key, last => MarketOf(last.Value.Quote)), ignoreOrder: true);
        foreach (var (symbol, quote) in published)
        {
            quote.QuotedAt!.Value.ShouldBeGreaterThanOrEqualTo(lastReceived[symbol].QuotedAt);
            quote.QuotedAt!.Value.ShouldBeLessThan(lastReceived[symbol].QuotedAt.AddMilliseconds(1));
        }
    }

    [Property(Arbitrary = [typeof(QuoteArrivalsArbitrary)], MaxTest = 500)]
    public void Two_feeders_receiving_the_same_connection_publish_the_same_timestamps_and_each_change_is_strictly_later(OneConnection connection)
    {
        var first = new OptionQuoteBook();
        var second = new OptionQuoteBook();
        var lastPublished = new Dictionary<string, ListedOptionQuote>();
        foreach (var update in connection.InArrivalOrder)
        {
            first.Record(update);
            second.Record(update);
            var fromFirst = first.TakeChangedChains().SelectMany(chain => chain.Quotes).ToArray();
            second.TakeChangedChains().SelectMany(chain => chain.Quotes).ShouldBe(fromFirst);
            foreach (var quote in fromFirst)
            {
                if (lastPublished.TryGetValue(quote.VenueSymbol, out var previous) && MarketOf(previous) != MarketOf(quote))
                {
                    quote.QuotedAt!.Value.ShouldBeGreaterThan(previous.QuotedAt!.Value);
                }

                lastPublished[quote.VenueSymbol] = quote;
            }
        }
    }

    [Property(Arbitrary = [typeof(QuoteArrivalsArbitrary)], MaxTest = 500)]
    public void A_published_chain_is_stamped_with_the_latest_time_of_its_options(OneConnection connection)
    {
        var book = new OptionQuoteBook();
        foreach (var update in connection.InArrivalOrder)
        {
            book.Record(update);
            foreach (var chain in book.TakeChangedChains())
            {
                chain.QuotedAt.ShouldBe(chain.Quotes.Max(quote => quote.QuotedAt!.Value));
            }
        }
    }

    [Property(Arbitrary = [typeof(QuoteArrivalsArbitrary)], MaxTest = 300)]
    public void A_quote_without_a_venue_timestamp_always_replaces_the_one_kept(QuoteArrivals arrivals)
    {
        var book = new OptionQuoteBook();
        foreach (var update in arrivals.Received)
        {
            book.Record(update);
        }

        var first = arrivals.Published[0];
        var undated = first with { Quote = first.Quote with { QuotedAt = null, BidPrice = 9_999m } };
        book.Record(undated);

        book.TakeChangedChains().SelectMany(chain => chain.Quotes).ShouldContain(undated.Quote);
    }

    private static void Remember(IReadOnlyList<OptionChainQuotes> chains, Dictionary<string, ListedOptionQuote> published)
    {
        foreach (var quote in chains.SelectMany(chain => chain.Quotes))
        {
            published[quote.VenueSymbol] = quote;
        }
    }
}
