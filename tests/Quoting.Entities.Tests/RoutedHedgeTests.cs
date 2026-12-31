using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public sealed class RoutedHedgeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly VenueOrderBook Kraken = BookOf("Kraken", 0.001m, (101m, 2m), (102m, 10m));
    private static readonly VenueOrderBook Bybit = BookOf("Bybit", 0.002m, (101.5m, 3m), (103m, 10m));

    private static VenueOrderBook BookOf(string venue, decimal fee, params (decimal Price, decimal Units)[] asks) =>
        new(venue, fee, [new(99m, 1m)], [.. asks.Select(ask => new BookLevel(ask.Price, ask.Units))]);

    private static ChildOrderReport InFull(ChildOrder order) => new(order.Units, order.LimitPrice);

    [Fact]
    public void A_hedge_sends_each_venue_one_order_within_the_worst_price_of_its_share()
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, 6m, null);

        var sent = hedge.Route([Kraken, Bybit], Now);

        sent.Select(order => (order.Venue, order.Units, order.LimitPrice, order.TakerFee, order.SentAt, order.State))
            .ShouldBe([("Kraken", 3m, 102m, 0.001m, Now, ChildOrderState.Sent), ("Bybit", 3m, 101.5m, 0.002m, Now, ChildOrderState.Sent)]);
        sent.Select(order => order.ChildId).Distinct().Count().ShouldBe(2);
        hedge.Children.ShouldBe(sent);
        (hedge.UnitsToRoute, hedge.Filled, hedge.AveragePrice).ShouldBe((0m, 0m, null));
    }

    [Fact]
    public void What_a_venue_did_not_fill_goes_to_another_one_and_never_back_to_it()
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, 6m, null);
        var first = hedge.Route([Kraken, Bybit], Now);
        hedge.Record(first[0].ChildId, new ChildOrderReport(1m, 101m));
        hedge.Record(first[1].ChildId, InFull(first[1]));

        var second = hedge.Route([Kraken, Bybit], Now);
        hedge.Record(second[0].ChildId, InFull(second[0]));

        hedge.Children.Select(order => order.State).ShouldBe([ChildOrderState.PartiallyFilled, ChildOrderState.Filled, ChildOrderState.Filled]);
        second.ShouldHaveSingleItem().ShouldSatisfyAllConditions(order => order.Venue.ShouldBe("Bybit"), order => order.Units.ShouldBe(2m));
        hedge.MayRouteAgain.ShouldBeFalse();
        hedge.SumPerVenue().ShouldBe([new VenueShare("Kraken", 1m, 101m, 0.101m), new VenueShare("Bybit", 5m, 101.5m, 1.015m)]);
        (hedge.Filled, hedge.Fees, hedge.AveragePrice).ShouldBe((6m, 1.116m, 608.5m / 6m));
        hedge.BestVenue.ShouldBe(new VenueShare("Kraken", 6m, 610m / 6m, 0.61m));
        hedge.SavedAgainstBestVenue.ShouldNotBeNull().ShouldBe(610.61m - 609.616m, 0.000001m);
    }

    [Fact]
    public void A_sale_is_compared_with_the_venue_that_would_have_paid_the_most_once_its_fee_is_taken()
    {
        VenueOrderBook[] books = [new("Kraken", 0.01m, [new(100m, 5m)], []), new("Bybit", 0m, [new(99.5m, 1m), new(98m, 5m)], [])];
        var hedge = new RoutedHedge(HedgeSide.Sell, 2m, null);

        foreach (var order in hedge.Route(books, Now))
        {
            hedge.Record(order.ChildId, new ChildOrderReport(order.Units, order.LimitPrice));
        }

        hedge.SumPerVenue().ShouldBe([new VenueShare("Bybit", 1m, 99.5m, 0m), new VenueShare("Kraken", 1m, 100m, 1m)]);
        hedge.BestVenue.ShouldBe(new VenueShare("Kraken", 2m, 100m, 2m));
        hedge.SavedAgainstBestVenue.ShouldBe(0.5m);
    }

    [Fact]
    public void A_hedge_no_single_venue_could_take_or_not_filled_yet_is_compared_with_none()
    {
        var tooLarge = new RoutedHedge(HedgeSide.Buy, 20m, null);
        var kept = new RoutedHedge(HedgeSide.Buy, 2m, null, null, new VenueShare("Kraken", 2m, 101m, 0m));

        foreach (var order in tooLarge.Route([Kraken, Bybit], Now))
        {
            tooLarge.Record(order.ChildId, InFull(order));
        }

        (tooLarge.Filled, tooLarge.BestVenue, tooLarge.SavedAgainstBestVenue).ShouldBe((20m, null, null));
        (kept.BestVenue?.Venue, kept.SavedAgainstBestVenue).ShouldBe(("Kraken", null));
    }

    [Fact]
    public void A_venue_that_refuses_is_left_out_with_its_reason()
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, 2m, null);
        var first = hedge.Route([Kraken, Bybit], Now).ShouldHaveSingleItem();

        hedge.Record(first.ChildId, new ChildOrderReport(0m, 101m, "halted"));

        hedge.Children[0].ShouldSatisfyAllConditions(
            order => order.State.ShouldBe(ChildOrderState.Rejected),
            order => order.Rejection.ShouldBe("halted"),
            order => (order.UnitsHeld, order.Price).ShouldBe((0m, 0m)));
        hedge.SumPerVenue().ShouldBeEmpty();
        hedge.Route([Kraken, Bybit], Now).ShouldHaveSingleItem().Venue.ShouldBe("Bybit");
    }

    [Fact]
    public void The_quantity_of_an_order_without_an_answer_is_held_until_its_venue_tells_what_became_of_it()
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, 6m, null);
        var sent = hedge.Route([Kraken, Bybit], Now);

        hedge.Record(sent[0].ChildId, null);
        hedge.Record(sent[1].ChildId, new ChildOrderReport(0m, 0m, "halted"));

        hedge.OpenChildren.ShouldHaveSingleItem().State.ShouldBe(ChildOrderState.Unanswered);
        hedge.UnitsToRoute.ShouldBe(3m);
        hedge.Route([Kraken, Bybit, BookOf("OKX", 0m, (104m, 100m))], Now).ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            order => order.Venue.ShouldBe("OKX"),
            order => order.Units.ShouldBe(3m));

        hedge.Record(sent[0].ChildId, InFull(sent[0]));

        hedge.OpenChildren.ShouldHaveSingleItem().Venue.ShouldBe("OKX");
        hedge.Filled.ShouldBe(3m);
    }

    [Theory]
    [InlineData(-1, 101)]
    [InlineData(2.1, 101)]
    [InlineData(1, 0)]
    public void An_answer_that_cannot_be_true_is_no_answer(double filled, double price)
    {
        var order = new ChildOrder(Guid.NewGuid(), "Kraken", 2m, 101m, 0m, Now);

        var after = order.After(new ChildOrderReport((decimal)filled, (decimal)price));

        (after.State, after.Filled, after.UnitsHeld).ShouldBe((ChildOrderState.Unanswered, 0m, 2m));
    }

    [Fact]
    public void An_order_already_answered_ignores_another_answer_and_an_unknown_order_changes_nothing()
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, 2m, null);
        var order = hedge.Route([Kraken], Now).ShouldHaveSingleItem();
        hedge.Record(order.ChildId, InFull(order));

        hedge.Record(order.ChildId, new ChildOrderReport(0m, 0m, "late"));
        hedge.Record(Guid.NewGuid(), null);

        hedge.Children.ShouldHaveSingleItem().State.ShouldBe(ChildOrderState.Filled);
        hedge.Filled.ShouldBe(2m);
    }

    [Fact]
    public void Nothing_is_sent_when_the_books_cannot_fill_the_whole_hedge_within_its_limit()
    {
        new RoutedHedge(HedgeSide.Buy, 6m, 101.5m).Route([Kraken, Bybit], Now).ShouldBeEmpty();
        new RoutedHedge(HedgeSide.Buy, 5m, 101.5m).Route([Kraken, Bybit], Now).Sum(order => order.Units).ShouldBe(5m);
    }

    [Fact]
    public void A_later_round_takes_what_is_left_in_the_books_even_when_it_is_not_enough()
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, 6m, null);
        foreach (var order in hedge.Route([Kraken, Bybit], Now))
        {
            hedge.Record(order.ChildId, order.Venue == "Kraken" ? new ChildOrderReport(0m, 0m, "halted") : InFull(order));
        }

        hedge.Route([BookOf("Bybit", 0m, (102m, 1m))], Now).ShouldHaveSingleItem().Units.ShouldBe(1m);
    }

    [Fact]
    public void A_hedge_stops_after_three_rounds()
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, 6m, null);
        foreach (var venue in new[] { "a", "b", "c" })
        {
            hedge.MayRouteAgain.ShouldBeTrue();
            var order = hedge.Route([BookOf(venue, 0m, (100m, 10m))], Now).ShouldHaveSingleItem();
            hedge.Record(order.ChildId, new ChildOrderReport(0m, 0m, "halted"));
        }

        hedge.MayRouteAgain.ShouldBeFalse();
        hedge.Route([BookOf("d", 0m, (100m, 10m))], Now).ShouldBeEmpty();
    }

    [Fact]
    public void A_hedge_read_again_from_its_orders_holds_the_same_quantities()
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, 6m, null);
        var sent = hedge.Route([Kraken, Bybit], Now);
        hedge.Record(sent[0].ChildId, InFull(sent[0]));

        var restored = new RoutedHedge(HedgeSide.Buy, 6m, null, hedge.Children);

        (restored.UnitsToRoute, restored.Filled).ShouldBe((0m, 3m));
        restored.OpenChildren.ShouldBe([sent[1]]);
    }

    [Property]
    public bool A_hedge_never_holds_more_than_was_asked_whatever_the_venues_answer(byte asked, (byte Price, byte Units)[] levels, byte[] answers)
    {
        var hedge = new RoutedHedge(HedgeSide.Buy, asked, null);
        VenueOrderBook[] books = [.. levels.Select((level, index) => BookOf($"venue {index % 4}", 0m, (100m + level.Price, level.Units)))];
        var next = 0;
        for (var round = 0; round < RoutedHedge.MaximumRounds; round++)
        {
            foreach (var order in hedge.Route(books, Now))
            {
                var answer = answers.Length == 0 ? 0 : answers[next++ % answers.Length];
                hedge.Record(order.ChildId, answer % 3 == 0 ? null : new ChildOrderReport(Math.Min(answer, order.Units), order.LimitPrice));
            }

            if (hedge.Children.Sum(order => order.UnitsHeld) + hedge.UnitsToRoute != asked)
            {
                return false;
            }
        }

        foreach (var open in hedge.OpenChildren.ToArray())
        {
            hedge.Record(open.ChildId, InFull(open));
        }

        return hedge.Filled <= asked;
    }
}
