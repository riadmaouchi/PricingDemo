using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Pricing.Entities.Tests;

public sealed record SpotArrivals(VenueSpotQuote[] Published, VenueSpotQuote[] Received);

public sealed record ChainArrivals(VenueOptionTick[] Published, VenueOptionTick[][] ReceivedInBatches);

public static class ArrivalsArbitrary
{
    private static readonly DateTimeOffset Origin = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly string[] Venues = ["binance", "okx", "bybit", "coinbase", "kraken"];

    private static Gen<T[]> TwoFeedersInAnyOrder<T>(T[] published) =>
        from duplicatedBy in Gen.Choose(1, 2).ArrayOf(published.Length)
        from keys in Gen.Choose(0, int.MaxValue).ArrayOf(published.Length * 2)
        select published
            .SelectMany((item, index) => Enumerable.Repeat(item, duplicatedBy[index]))
            .Select((item, index) => (item, key: keys[index % keys.Length] ^ index))
            .OrderBy(entry => entry.key)
            .Select(entry => entry.item)
            .ToArray();

    public static Arbitrary<SpotArrivals> Spots() =>
        (from count in Gen.Choose(1, 40)
         from venueIndexes in Gen.Choose(0, Venues.Length - 1).ArrayOf(count)
         from prices in Gen.Choose(50_000, 70_000).ArrayOf(count)
         let published = venueIndexes
             .Select((venue, index) => new VenueSpotQuote(Venues[venue], prices[index], Origin.AddMilliseconds(index * 7)))
             .ToArray()
         from received in TwoFeedersInAnyOrder(published)
         select new SpotArrivals(published, received))
        .ToArbitrary();

    public static Arbitrary<ChainArrivals> Chains() =>
        (from count in Gen.Choose(1, 40)
         from symbolIndexes in Gen.Choose(0, 5).ArrayOf(count)
         from bids in Gen.Choose(1, 500).ArrayOf(count)
         let published = symbolIndexes
             .Select((symbol, index) => new VenueOptionTick(
                 $"BTC-25DEC26-{60_000 + (symbol * 1_000)}-C",
                 60_000 + (symbol * 1_000),
                 OptionRight.Call,
                 new OptionMarketQuote(bids[index], bids[index] + 5, bids[index] + 2.5, 0.55),
                 Origin.AddMilliseconds(index * 7)))
             .ToArray()
         from received in TwoFeedersInAnyOrder(published)
         from batchSize in Gen.Choose(1, 6)
         select new ChainArrivals(published, [.. received.Chunk(batchSize)]))
        .ToArbitrary();
}

public sealed class ActiveActiveArbitrationProperties
{
    private static readonly DateTimeOffset Origin = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    [Property(Arbitrary = [typeof(ArrivalsArbitrary)], MaxTest = 500)]
    public void The_composite_spot_keeps_the_newest_quote_of_each_venue_whatever_the_order_and_duplicates(SpotArrivals arrivals)
    {
        var composite = new CompositeSpot(TimeSpan.FromHours(1));
        foreach (var quote in arrivals.Received)
        {
            composite.Record(quote);
        }

        composite.LatestByVenue.OrderBy(quote => quote.Venue, StringComparer.Ordinal).ShouldBe(
            arrivals.Published.GroupBy(quote => quote.Venue).Select(venue => venue.MaxBy(quote => quote.QuotedAt)).OrderBy(quote => quote.Venue, StringComparer.Ordinal));
    }

    [Property(Arbitrary = [typeof(ArrivalsArbitrary)], MaxTest = 500)]
    public void The_composite_spot_is_the_median_of_the_newest_venue_prices_and_stays_within_them(SpotArrivals arrivals)
    {
        var composite = new CompositeSpot(TimeSpan.FromHours(1));
        foreach (var quote in arrivals.Received)
        {
            composite.Record(quote);
        }

        var newest = arrivals.Published.GroupBy(quote => quote.Venue).Select(venue => venue.MaxBy(quote => quote.QuotedAt).Price).ToArray();
        var index = composite.IndexAt(Origin.AddMinutes(1)).ShouldNotBeNull();

        index.Price.ShouldBeInRange(newest.Min(), newest.Max());
        index.Price.ShouldBe(CompositeSpot.Median([.. newest]), 1e-9);
        composite.LastContributorCount.ShouldBe(newest.Length);
    }

    [Property(Arbitrary = [typeof(ArrivalsArbitrary)], MaxTest = 500)]
    public void A_venue_chain_keeps_the_newest_tick_of_each_option_whatever_the_order_duplicates_and_batches(ChainArrivals arrivals)
    {
        var chain = new VenueChainQuotes();
        foreach (var batch in arrivals.ReceivedInBatches)
        {
            chain.Merge(batch);
        }

        chain.Latest.OrderBy(tick => tick.VenueSymbol, StringComparer.Ordinal).ShouldBe(
            arrivals.Published.GroupBy(tick => tick.VenueSymbol).Select(option => option.MaxBy(tick => tick.QuotedAt)).OrderBy(tick => tick.VenueSymbol, StringComparer.Ordinal));
        chain.LatestQuotedAt.ShouldBe(arrivals.Published.Max(tick => tick.QuotedAt));
    }

    [Property(Arbitrary = [typeof(ArrivalsArbitrary)], MaxTest = 300)]
    public void Receiving_every_copy_a_second_time_changes_nothing(ChainArrivals arrivals)
    {
        var chain = new VenueChainQuotes();
        foreach (var batch in arrivals.ReceivedInBatches)
        {
            chain.Merge(batch);
        }

        var before = chain.Latest.ToArray();

        chain.Merge(arrivals.Published).ShouldBeFalse();
        chain.Latest.ShouldBe(before, ignoreOrder: true);
    }
}
