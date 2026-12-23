using MarketData.Entities;
using Microsoft.Coyote.Specifications;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(TradedVolumeBook))]
public static class TradedVolumeBookConcurrencyScenarios
{
    private static readonly DateTimeOffset Second = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    public static async Task TradesRecordedWhileSecondsAreTakenAreEachCountedOnceOrRefused()
    {
        var book = new TradedVolumeBook();
        var venues = new[] { "binance", "coinbase" };
        var recorded = new int[venues.Length];
        var taken = new List<TradedSecond>();
        var recorders = venues.Select((venue, index) => Task.Run(() =>
        {
            for (var trade = 0; trade < 3; trade++)
            {
                if (book.Record(new UnderlyingPriceQuote("BTC", 100, Second.AddMilliseconds(trade * 400), venue, TradedQuantity: 1)))
                {
                    recorded[index]++;
                }
            }
        })).ToArray();
        var taker = Task.Run(() =>
        {
            for (var round = 0; round < 2; round++)
            {
                taken.AddRange(book.TakeFinishedSeconds(Second.AddSeconds(5)));
            }
        });

        await Task.WhenAll(recorders.Append(taker));
        taken.AddRange(book.TakeFinishedSeconds(Second.AddSeconds(5)));

        for (var index = 0; index < venues.Length; index++)
        {
            var ofVenue = taken.Where(second => second.Venue == venues[index]).ToList();
            Specification.Assert(ofVenue.Count <= 1, $"A second of {venues[index]} was published twice.");
            Specification.Assert(ofVenue.Sum(second => second.Volume) == recorded[index], $"A trade of {venues[index]} counted as recorded was lost or counted twice.");
        }
    }
}
