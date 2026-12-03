using MarketData.Entities;
using Microsoft.Coyote.Specifications;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(VenueSpotBook))]
public static class VenueSpotBookConcurrencyScenarios
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    public static async Task VenueTicksRecordedWhilePublishingAreNeverLostNorPublishedTwice()
    {
        var book = new VenueSpotBook();
        var venues = new[] { "binance", "coinbase" };
        var published = new List<UnderlyingPriceQuote>();
        var recorders = venues.Select(venue => Task.Run(() =>
        {
            for (var tick = 1; tick <= 3; tick++)
            {
                book.Record(new UnderlyingPriceQuote("BTC", 60_000 + tick, Now.AddMilliseconds(tick), venue));
            }
        })).ToArray();
        var publisher = Task.Run(() =>
        {
            for (var publication = 0; publication < 3; publication++)
            {
                published.AddRange(book.TakeChangedQuotes());
            }
        });

        await Task.WhenAll(recorders.Append(publisher));
        published.AddRange(book.TakeChangedQuotes());

        foreach (var venue in venues)
        {
            var ofVenue = published.Where(quote => quote.Source == venue).ToList();
            Specification.Assert(ofVenue.Count > 0 && ofVenue[^1].Price == 60_003, $"The latest tick of {venue} was lost.");
            Specification.Assert(ofVenue.Select(quote => quote.QuotedAt).Distinct().Count() == ofVenue.Count, $"A tick of {venue} was published twice.");
        }

        Specification.Assert(book.TakeChangedQuotes().Count == 0, "A venue stayed flagged as changed after its latest tick was published.");
    }
}
