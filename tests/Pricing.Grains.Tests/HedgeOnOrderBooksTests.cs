using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.Adapters.OrderBooks;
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
        await fixture.FlattenTheDeskAsync();

        hedge.Venue.ShouldBe("Bitstamp + Kraken");
        (hedge.Routing?.BestVenue, hedge.Routing?.SavedAgainstBestVenue, hedge.Routing?.Orders.Count).ShouldBe((null, null, 2));
        hedge.Price.ShouldBe(decimal.Round(150_050m / 3m, 8));
        hedge.Fees.ShouldBe(200.06m);
        hedge.Shares.ShouldBe([new HedgeVenueShare("Bitstamp", 2m, 50_020m, 100.04m), new HedgeVenueShare("Kraken", 1m, 50_010m, 100.02m)]);
        (await Desk.DescribeDeskAsync()).Hedges.ShouldNotBeNull().Single(line => line.HedgeId == hedge.HedgeId).Fees.ShouldBe(200.06m);
    }

    [Fact]
    public async Task A_simulated_market_shows_the_books_of_every_venue_around_its_spot_and_the_refusal_of_the_one_told_to()
    {
        await QuotedAsync("SIMBOOKCOIN", 50_000);
        var books = new SimulatedVenueOrderBooks(fixture.Cluster.GrainFactory, Options.Create(new HedgeOrderBooksOptions { Simulated = true }));
        var entry = new SimulatedOrderEntry(new DollarOrderBooks(fixture.Cluster.GrainFactory, books), "OKX");
        ChildOrder OrderTo(string venue) => new(Guid.NewGuid(), venue, 0.2m, 50_005m, 0.001m, TestClock.Current.GetUtcNow());

        (await books.ReadAsync("SIMBOOKCOIN")).Select(book => (book.Venue, book.TakerFee, book.Asks[0].Price)).ShouldBe(
            [("Kraken", 0.008m, 50_005m), ("Coinbase", 0.006m, 50_005m), ("Bitstamp", 0.004m, 50_005m), ("OKX", 0.001m, 50_005m), ("Binance", 0.001m, 50_005m), ("Bybit", 0.001m, 50_005m)], ignoreOrder: true);
        (await books.ReadAsync("SIMBOOKCOIN", "Bybit")).ShouldHaveSingleItem().Venue.ShouldBe("Bybit");
        (await books.ReadAsync("NEVERQUOTEDCOIN")).ShouldBeEmpty();
        (await entry.SendAsync("SIMBOOKCOIN", HedgeSide.Buy, OrderTo("OKX"))).ShouldBe(new ChildOrderReport(0m, 0m, SimulatedOrderEntry.VenueUnavailable));
        (await entry.SendAsync("SIMBOOKCOIN", HedgeSide.Buy, OrderTo("Binance"))).ShouldBe(new ChildOrderReport(0.2m, 50_005m));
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
        await fixture.FlattenTheDeskAsync();

        (atTheSpot.Price, atTheSpot.Venue, atTheSpot.Fees, atTheSpot.Shares).ShouldBe((50_000m, SimulatedHedgeVenue.Name, 0m, null));
    }

    [Fact]
    public async Task The_cost_of_a_hedge_is_read_on_the_books_at_once_and_in_slices_without_sending_anything()
    {
        await QuotedAsync("COSTCOIN", 50_000);
        OrderBooksForTests.Shared.Show(
            "COSTCOIN",
            new VenueOrderBook("Kraken", 0m, [new(49_990m, 1m)], [new(50_010m, 1m), new(50_100m, 2m)]),
            BookOf("Coinbase", 0m, 40_000m, 40_010m, 100m));
        var costs = fixture.Cluster.GrainFactory.GetGrain<IHedgeCostGrain>("COSTCOIN");
        var hedgesBefore = (await Desk.DescribeDeskAsync()).Hedges?.Count(hedge => hedge.UnderlyingSymbol == "COSTCOIN") ?? 0;

        (await costs.EstimateAsync("Buy", 3m, TimeSpan.FromMinutes(30))).ShouldBe(new HedgeCostView(210m, 30m));
        (await costs.EstimateAsync("Sell", 3m, TimeSpan.FromMinutes(30))).ShouldBe(new HedgeCostView(null, 30m));
        (await costs.EstimateAsync("Buy", 0m, TimeSpan.FromMinutes(30))).ShouldBe(new HedgeCostView(null, null));
        (await costs.EstimateAsync("Buy", -1m, TimeSpan.FromMinutes(30))).ShouldBe(new HedgeCostView(null, null));
        (await costs.EstimateAsync("buy", 1m, TimeSpan.FromMinutes(30))).ShouldBe(new HedgeCostView(null, null));
        (await costs.EstimateAsync("Both", 1m, TimeSpan.FromMinutes(30))).ShouldBe(new HedgeCostView(null, null));
        (await fixture.Cluster.GrainFactory.GetGrain<IHedgeCostGrain>("UNQUOTEDCOSTCOIN").EstimateAsync("Buy", 1m, TimeSpan.FromMinutes(30))).ShouldBe(new HedgeCostView(null, null));
        ((await Desk.DescribeDeskAsync()).Hedges?.Count(hedge => hedge.UnderlyingSymbol == "COSTCOIN") ?? 0).ShouldBe(hedgesBefore);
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
        await fixture.FlattenTheDeskAsync();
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
        await fixture.FlattenTheDeskAsync();

        beyond.Filled.ShouldBe(0m);
        done.AveragePrice.ShouldBe(49_995m);
        done.Slices.Sum(slice => slice.Fees).ShouldBe(49.995m);
    }

    [Fact]
    public async Task What_a_venue_refuses_is_sent_to_the_others_and_the_part_nobody_fills_is_left_out()
    {
        await QuotedAsync("REFUSECOIN", 50_000);
        OrderBooksForTests.Shared.Show("REFUSECOIN", BookOf("Kraken", 0m, 49_990m, 50_000m, 2m), BookOf("Bitstamp", 0m, 49_980m, 50_020m, 2m));
        OrderEntryForTests.Answer("REFUSECOIN", "Kraken", new ChildOrderReport(0m, 0m, "halted"));

        var hedge = (await Desk.HedgeAsync("REFUSECOIN", "Buy", 3m, "alice")).Hedge.ShouldNotBeNull();
        var status = await Desk.DescribeDeskAsync();
        await fixture.FlattenTheDeskAsync();

        (hedge.Units, hedge.Venue, hedge.Price).ShouldBe((3m, "Bitstamp", 50_020m));
        OrderEntryForTests.SentOn("REFUSECOIN").Select(order => (order.Venue, order.Units)).ShouldBe([("Kraken", 2m), ("Bitstamp", 1m), ("Bitstamp", 2m)]);
        hedge.Routing!.Orders.Select(order => (order.Venue, order.State, order.Rejection)).ShouldBe([("Kraken", "Rejected", "halted"), ("Bitstamp", "Filled", null), ("Bitstamp", "Filled", null)]);
        status.Exposure!.ShouldContain(new DeskUnderlyingExposure("REFUSECOIN", 150_060m, 0m));
    }

    [Fact]
    public async Task A_hedge_partly_filled_is_booked_for_what_was_filled()
    {
        await QuotedAsync("PARTCOIN", 50_000);
        OrderBooksForTests.Shared.Show("PARTCOIN", BookOf("Kraken", 0m, 49_990m, 50_000m, 2m));
        OrderEntryForTests.Answer("PARTCOIN", "Kraken", new ChildOrderReport(0.5m, 50_000m));

        var hedge = (await Desk.HedgeAsync("PARTCOIN", "Buy", 2m, "alice")).Hedge.ShouldNotBeNull();
        var status = await Desk.DescribeDeskAsync();
        await fixture.FlattenTheDeskAsync();

        hedge.Units.ShouldBe(0.5m);
        var routing = hedge.Routing.ShouldNotBeNull();
        (routing.UnitsAsked, routing.BestVenue, routing.SavedAgainstBestVenue).ShouldBe((2m, new HedgeVenueShare("Kraken", 2m, 50_000m, 0m), 0m));
        var sent = OrderEntryForTests.SentOn("PARTCOIN").ShouldHaveSingleItem();
        routing.Orders.ShouldBe([new HedgeChildOrderLine("Kraken", 2m, 50_000m, sent.SentAt, "PartiallyFilled", 0.5m, 50_000m, null)]);
        status.Exposure!.ShouldContain(new DeskUnderlyingExposure("PARTCOIN", 25_000m, 0m));
    }

    [Fact]
    public async Task A_hedge_a_venue_does_not_answer_is_booked_once_it_does_and_nothing_more_is_sent()
    {
        await QuotedAsync("SILENTCOIN", 50_000);
        OrderBooksForTests.Shared.Show("SILENTCOIN", BookOf("Kraken", 0m, 49_990m, 50_000m, 2m), BookOf("Bitstamp", 0m, 49_980m, 50_020m, 2m));
        OrderEntryForTests.KeepSilent("SILENTCOIN", "Kraken");

        var outcome = await Desk.HedgeAsync("SILENTCOIN", "Buy", 3m, "alice");
        var before = await Desk.DescribeDeskAsync();
        OrderEntryForTests.Answer("SILENTCOIN", "Kraken", new ChildOrderReport(1.5m, 50_000m));
        await UntilAsync(async () => (await Desk.DescribeDeskAsync()).Hedges?.Any(line => line.UnderlyingSymbol == "SILENTCOIN") == true);
        var hedge = (await Desk.DescribeDeskAsync()).Hedges!.Single(line => line.UnderlyingSymbol == "SILENTCOIN");
        await fixture.FlattenTheDeskAsync();

        outcome.ShouldBe(new HedgeOutcome(false, "AwaitingVenue", null));
        (before.Hedges ?? []).ShouldNotContain(line => line.UnderlyingSymbol == "SILENTCOIN");
        var held = before.AwaitedHedges.ShouldNotBeNull().Single(line => line.UnderlyingSymbol == "SILENTCOIN");
        (held.Side, held.Units, held.HedgeId).ShouldBe(("Buy", 3m, hedge.HedgeId));
        (await Desk.DescribeDeskAsync()).AwaitedHedges.ShouldNotBeNull().ShouldNotContain(line => line.UnderlyingSymbol == "SILENTCOIN");
        (hedge.Units, hedge.DecidedBy).ShouldBe((2.5m, "alice"));
        hedge.Shares.ShouldBe([new HedgeVenueShare("Kraken", 1.5m, 50_000m, 0m), new HedgeVenueShare("Bitstamp", 1m, 50_020m, 0m)]);
        OrderEntryForTests.SentOn("SILENTCOIN").Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_cancelled_order_still_takes_the_slice_a_venue_answers_late()
    {
        await QuotedAsync("LATECOIN", 50_000);
        OrderBooksForTests.Shared.Show("LATECOIN", BookOf("Kraken", 0m, 49_990m, 50_000m, 100m));
        OrderEntryForTests.KeepSilent("LATECOIN", "Kraken");
        var order = fixture.Cluster.GrainFactory.GetGrain<IHedgeOrderGrain>(Guid.NewGuid());
        var now = TestClock.Current.GetUtcNow();

        await order.StartAsync(new HedgeOrderTerms("LATECOIN", "Buy", 1m, "Twap", now.AddSeconds(-30), now.AddSeconds(30), null, "alice"));
        await UntilAsync(() => Task.FromResult(OrderEntryForTests.SentOn("LATECOIN").Count > 0));
        var cancelled = await order.CancelAsync("alice");
        var sent = OrderEntryForTests.SentOn("LATECOIN").ShouldHaveSingleItem();
        OrderEntryForTests.Answer("LATECOIN", "Kraken", new ChildOrderReport(sent.Units, 50_000m));
        await UntilAsync(async () => (await order.DescribeAsync()).Filled > 0m);
        var done = await order.DescribeAsync();
        await fixture.FlattenTheDeskAsync();

        (cancelled.State, cancelled.Filled).ShouldBe(("Cancelled", 0m));
        (done.State, done.Filled).ShouldBe(("Cancelled", sent.Units));
        done.Slices.ShouldHaveSingleItem().Routing.ShouldNotBeNull().BestVenue.ShouldBe(new HedgeVenueShare("Kraken", sent.Units, 50_000m, 0m));
        OrderEntryForTests.SentOn("LATECOIN").Count.ShouldBe(1);
    }
}
