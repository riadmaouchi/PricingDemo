using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using MarketData.Entities;
using Pricing.Entities;

namespace MarketData.Scenarios.Tests;

public sealed record VenueStream(OptionQuoteUpdate[] Updates, bool[] LostByTheSecondFeeder, int[] DeliveryKeys);

public static class VenueStreamArbitrary
{
    private static readonly DateTimeOffset Origin = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    public static Arbitrary<VenueStream> Streams() =>
        (from count in Gen.Choose(1, 30)
         from symbols in Gen.Choose(0, 2).ArrayOf(count)
         from bids in Gen.Choose(1, 40).ArrayOf(count)
         from steps in Gen.Frequency((3, Gen.Constant(0)), (1, Gen.Choose(1, 3))).ArrayOf(count)
         from lost in Gen.Frequency((3, Gen.Constant(false)), (1, Gen.Constant(true))).ArrayOf(count)
         from keys in Gen.Choose(0, int.MaxValue).ArrayOf(count * 4)
         select new VenueStream(
             [
                 .. symbols.Select((symbol, index) =>
                 {
                     var quotedAt = Origin.AddMilliseconds(steps.Take(index + 1).Sum());
                     return new OptionQuoteUpdate(
                         "BTC",
                         new DateOnly(2026, 12, 25),
                         "deribit",
                         quotedAt,
                         new ListedOptionQuote($"BTC-25DEC26-{60_000 + (symbol * 1_000)}-C", 60_000 + (symbol * 1_000), QuotedOptionRight.Call, bids[index], bids[index] + 5, null, 0.55, QuotedAt: quotedAt));
                 }),
             ],
             lost,
             keys))
        .ToArbitrary();
}

public sealed class SameInstantUpdatesAcrossFeederPairs
{
    [Property(Arbitrary = [typeof(VenueStreamArbitrary)], MaxTest = 1_000)]
    public void Pricing_ends_on_the_last_market_of_the_venue_whatever_the_order_of_both_feeders_copies_and_the_losses_of_one(VenueStream stream)
    {
        var complete = Publications(stream.Updates);
        var lossy = Publications([.. stream.Updates.Where((_, index) => !stream.LostByTheSecondFeeder[index])]);
        var pricing = new VenueChainQuotes();

        foreach (var publication in complete.Concat(lossy).Select((publication, index) => (publication, key: stream.DeliveryKeys[index % stream.DeliveryKeys.Length] ^ index)).OrderBy(entry => entry.key).Select(entry => entry.publication))
        {
            pricing.Merge(publication);
        }

        var lastMarketOfTheVenue = stream.Updates.GroupBy(update => update.Quote.VenueSymbol).ToDictionary(option => option.Key, option => option.Last().Quote.BidPrice);
        pricing.Latest.ToDictionary(tick => tick.VenueSymbol, tick => (decimal?)tick.Quote.BidPrice).ShouldBe(lastMarketOfTheVenue, ignoreOrder: true);
    }

    private static List<VenueOptionTick[]> Publications(IEnumerable<OptionQuoteUpdate> received)
    {
        var book = new OptionQuoteBook();
        var publications = new List<VenueOptionTick[]>();
        foreach (var update in received)
        {
            book.Record(update);
            publications.AddRange(book.TakeChangedChains().Select(chain => chain.Quotes.Select(quote => new VenueOptionTick(
                quote.VenueSymbol,
                (double)quote.Strike,
                OptionRight.Call,
                new OptionMarketQuote((double)quote.BidPrice!.Value, (double)quote.AskPrice!.Value, ((double)quote.BidPrice.Value + (double)quote.AskPrice.Value) / 2, quote.MarkImpliedVolatility ?? 0),
                quote.QuotedAt!.Value)).ToArray()));
        }

        return publications;
    }
}
