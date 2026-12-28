using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class HedgeOnOrderBooksTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);

    private IQuoteBlotterGrain Desk => fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    private static VenueOrderBook BookOf(string venue, decimal fee, decimal bid, decimal ask, decimal units) => new(venue, fee, [new(bid, units)], [new(ask, units)]);

    private async Task QuotedAsync(string underlyingSymbol, double price)
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol);
        var now = TestClock.Current.GetUtcNow();
        await underlying.QuoteVenueSpotAsync("kraken", price, now);
        await underlying.QuoteVenueSpotAsync("coinbase", price, now);
        await UntilAsync(async () => await underlying.DescribeCompositeSpotAsync() is not null);
    }

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (!await condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    [Fact]
    public async Task A_hedge_is_split_across_the_books_and_tells_the_fees_of_each_venue_apart_from_its_price()
    {
        await QuotedAsync("SPLITCOIN", 50_000);
        OrderBooksForTests.Shared.Show(
            "SPLITCOIN",
            BookOf("Kraken", 0.002m, 49_990m, 50_010m, 1m),
            BookOf("Bitstamp", 0.001m, 49_980m, 50_020m, 2m),
            BookOf("Coinbase", 0m, 40_000m, 40_010m, 100m));

        var hedge = (await Desk.HedgeAsync("splitcoin", "Buy", 3m, "alice")).Hedge.ShouldNotBeNull();
        await Desk.ReleaseExposureAsync([new DeskChainGreeks("SPLITCOIN", DateOnly.MaxValue, hedge.Units * hedge.Price, 0m)]);

        hedge.Venue.ShouldBe("Bitstamp + Kraken");
        hedge.Price.ShouldBe(decimal.Round(150_050m / 3m, 8));
        hedge.Fees.ShouldBe(200.06m);
        hedge.Shares.ShouldBe([new HedgeVenueShare("Bitstamp", 2m, 50_020m, 100.04m), new HedgeVenueShare("Kraken", 1m, 50_010m, 100.02m)]);
        (await Desk.DescribeDeskAsync()).Hedges.ShouldNotBeNull().Single(line => line.HedgeId == hedge.HedgeId).Fees.ShouldBe(200.06m);
    }

    [Fact]
    public async Task Books_too_thin_for_the_hedge_give_no_price_and_books_far_from_the_spot_are_ignored()
    {
        await QuotedAsync("THINCOIN", 50_000);
        await QuotedAsync("FARCOIN", 50_000);
        OrderBooksForTests.Shared.Show("THINCOIN", BookOf("Kraken", 0m, 49_990m, 50_010m, 1m));
        OrderBooksForTests.Shared.Show("FARCOIN", BookOf("Kraken", 0m, 40_000m, 40_010m, 100m));

        (await Desk.HedgeAsync("THINCOIN", "Buy", 1.5m, "alice")).ShouldBe(new HedgeOutcome(false, "NoVenuePrice", null));
        var atTheSpot = (await Desk.HedgeAsync("FARCOIN", "Buy", 1m, "alice")).Hedge.ShouldNotBeNull();
        await Desk.ReleaseExposureAsync([new DeskChainGreeks("FARCOIN", DateOnly.MaxValue, 50_000m, 0m)]);

        (atTheSpot.Price, atTheSpot.Venue, atTheSpot.Fees, atTheSpot.Shares).ShouldBe((50_000m, SimulatedHedgeVenue.Name, 0m, null));
    }

    [Fact]
    public async Task A_slice_sent_again_while_its_books_are_read_is_booked_once()
    {
        await QuotedAsync("TWICECOIN", 50_000);
        var books = new TaskCompletionSource<IReadOnlyList<VenueOrderBook>>(TaskCreationOptions.RunContinuationsAsynchronously);
        OrderBooksForTests.Shared.Answer("TWICECOIN", books.Task);
        var sliceId = Guid.NewGuid();

        var first = Desk.HedgeSliceAsync(sliceId, "TWICECOIN", "Buy", 1m, "alice");
        var again = Desk.HedgeSliceAsync(sliceId, "TWICECOIN", "Buy", 1m, "alice");
        await Desk.DescribeDeskAsync();
        books.SetResult([BookOf("Kraken", 0m, 49_990m, 50_000m, 10m)]);
        var outcomes = await Task.WhenAll(new[] { first, again });

        outcomes.ShouldAllBe(outcome => outcome.IsExecuted);
        var status = await Desk.DescribeDeskAsync();
        await Desk.ReleaseExposureAsync([new DeskChainGreeks("TWICECOIN", DateOnly.MaxValue, 50_000m, 0m)]);
        status.Exposure!.ShouldContain(new DeskUnderlyingExposure("TWICECOIN", 50_000m, 0m));
        status.Hedges!.Count(line => line.HedgeId == sliceId).ShouldBe(1);
    }

    [Fact]
    public async Task An_order_never_fills_beyond_its_limit_and_slices_again_once_the_books_come_back_within_it()
    {
        await QuotedAsync("LIMITCOIN", 50_000);
        OrderBooksForTests.Shared.Show("LIMITCOIN", BookOf("Kraken", 0.001m, 49_990m, 50_010m, 100m));
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var now = TestClock.Current.GetUtcNow();

        await order.StartAsync(new HedgeOrderTerms("LIMITCOIN", "Buy", 1m, "Twap", now, now.AddSeconds(2), 50_000m, "alice"));
        await UntilAsync(() => Task.FromResult(OrderBooksForTests.Shared.ReadingsOf("LIMITCOIN") >= 3));
        var beyond = await order.DescribeAsync();
        OrderBooksForTests.Shared.Show("LIMITCOIN", BookOf("Kraken", 0.001m, 49_980m, 49_995m, 100m));
        await UntilAsync(async () => (await order.DescribeAsync()).State == "Done");
        var done = await order.DescribeAsync();
        await Desk.ReleaseExposureAsync([new DeskChainGreeks("LIMITCOIN", DateOnly.MaxValue, done.Filled * 49_995m, 0m)]);

        beyond.Filled.ShouldBe(0m);
        done.AveragePrice.ShouldBe(49_995m);
        done.Slices.Sum(slice => slice.Fees).ShouldBe(49.995m);
    }
}
