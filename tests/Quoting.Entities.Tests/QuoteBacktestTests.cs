namespace Quoting.Entities.Tests;

public sealed class QuoteBacktestTests
{
    private static readonly DateTimeOffset Open = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption Call = new(new Guid(1, 0, 0, new byte[8]), "BTC", new DateOnly(2026, 12, 25), 60_000, QuotedRight.Call);
    private static readonly QuotedOption Put = new(new Guid(2, 0, 0, new byte[8]), "BTC", new DateOnly(2026, 12, 25), 60_000, QuotedRight.Put);

    private static readonly QuoteBacktestSettings OneTick = new(
        new AutomaticPricing(1, 0),
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromSeconds(2),
        TimeSpan.Zero);

    private static PricedInstant Priced(double seconds, double fair, double delta = 0.5) =>
        new(Open.AddSeconds(seconds), new OptionPricingInputs(fair, 5m, ScreenMarket.None, new PricingConditions(0.5, 4_000, 60_000, 60_000, 1, "Smile", null, ValuedAt: Open.AddSeconds(seconds), Delta: delta)));

    private static PricedInstant[] Market(int seconds, Func<int, double> fairAt, double delta = 0.5) =>
        [.. Enumerable.Range(0, seconds + 1).Select(second => Priced(second, fairAt(second), delta))];

    private static ReplayedRequest Request(int number, ClientSide side, decimal worstPrice, double seconds = 0, decimal quantity = 1m, QuotedOption? option = null) =>
        new(new Guid(number, 9, 9, new byte[8]), "client", option ?? Call, side, quantity, worstPrice, Open.AddSeconds(seconds));

    private static QuoteBacktestReport Run(IReadOnlyList<ReplayedRequest> requests, PricedInstant[] market, QuoteBacktestSettings? settings = null) =>
        QuoteBacktest.Run(requests, new Dictionary<Guid, IReadOnlyList<PricedInstant>> { [Call.OptionId] = market }, settings ?? OneTick);

    [Fact]
    public void On_a_flat_market_the_desk_earns_its_half_spread_on_each_side_and_keeps_it_at_every_mark_out()
    {
        var report = Run([Request(1, ClientSide.Buy, 1_005m, quantity: 1m), Request(2, ClientSide.Sell, 995m, quantity: 1m)], Market(90, _ => 1_000));

        report.Trades.Select(trade => (trade.Trade.Side, trade.Trade.Price, trade.EdgeAgainstTheFair, trade.Trade.ExecutedAt))
            .ShouldBe([(ClientSide.Buy, 1_005m, 5m, Open), (ClientSide.Sell, 995m, 5m, Open)]);
        report.HitRatio.ShouldBe(1m);
        report.EdgeInDollars.ShouldBe(10m);
        report.MarkOutInDollarsByHorizon.OrderBy(horizon => horizon.Key).Select(horizon => (horizon.Key, horizon.Value)).ShouldBe([(1_000L, 10m), (10_000L, 10m), (60_000L, 10m)]);
    }

    [Fact]
    public void A_wider_spread_trades_less_often_and_earns_more_on_each_trade()
    {
        ReplayedRequest[] requests = [Request(1, ClientSide.Buy, 1_005m), Request(2, ClientSide.Buy, 1_010m)];

        var tight = Run(requests, Market(90, _ => 1_000));
        var wide = Run(requests, Market(90, _ => 1_000), OneTick with { Pricing = new AutomaticPricing(2, 0) });

        (tight.HitRatio, tight.EdgeInDollars).ShouldBe((1m, 10m));
        (wide.HitRatio, wide.EdgeInDollars).ShouldBe((0.5m, 10m));
        wide.Trades.ShouldHaveSingleItem().Trade.RequestId.ShouldBe(requests[1].RequestId);
    }

    [Fact]
    public void A_market_that_rises_after_the_desk_sold_shows_in_the_mark_outs_and_not_in_the_edge()
    {
        var report = Run([Request(1, ClientSide.Buy, 1_005m, quantity: 1m)], Market(90, second => 1_000 + (second * 2)));

        report.EdgeInDollars.ShouldBe(5m);
        report.MarkOutInDollarsByHorizon[1_000].ShouldBe(3m);
        report.MarkOutInDollarsByHorizon[10_000].ShouldBe(-15m);
        report.MarkOutInDollarsByHorizon[60_000].ShouldBe(-115m);
    }

    [Fact]
    public void A_client_waits_for_the_market_to_reach_its_price_while_its_stream_lives()
    {
        var market = Market(90, second => second < 5 ? 1_100 : 1_000);

        Run([Request(1, ClientSide.Buy, 1_005m)], market).Trades.ShouldHaveSingleItem().Trade.ExecutedAt.ShouldBe(Open.AddSeconds(5));
        var expired = Run([Request(1, ClientSide.Buy, 1_005m)], market, OneTick with { StreamLifetime = TimeSpan.FromSeconds(4) });
        (expired.Trades.Count, expired.HitRatio).ShouldBe((0, 0m));
    }

    [Fact]
    public void A_hit_that_arrives_after_the_price_moved_away_is_refused_by_the_last_look()
    {
        var market = Market(90, second => second == 0 ? 1_000 : 1_100);

        var instant = Run([Request(1, ClientSide.Buy, 1_005m)], market);
        var slow = Run([Request(1, ClientSide.Buy, 1_005m)], market, OneTick with { ClientReaction = TimeSpan.FromSeconds(1) });

        (instant.Trades.Count, instant.RefusedHits).ShouldBe((1, 0));
        (slow.Trades.Count, slow.RefusedHits).ShouldBe((0, 1));
    }

    [Fact]
    public void No_price_is_given_on_a_market_that_stopped_or_has_not_started()
    {
        Run([Request(1, ClientSide.Buy, 1_005m, seconds: 20)], [Priced(0, 1_000)]).Trades.ShouldBeEmpty();
        Run([Request(1, ClientSide.Buy, 1_005m)], [Priced(40, 1_000)]).Trades.ShouldBeEmpty();
        Run([Request(1, ClientSide.Buy, 1_005m, option: Put)], Market(90, _ => 1_000)).Trades.ShouldBeEmpty();
    }

    [Fact]
    public void A_mark_out_beyond_the_recorded_market_is_left_out()
    {
        var report = Run([Request(1, ClientSide.Buy, 1_005m)], Market(10, _ => 1_000));

        report.MarkOutInDollarsByHorizon.Keys.Order().ShouldBe([1_000L, 10_000L]);
    }

    [Fact]
    public void The_peak_exposure_is_the_largest_the_desk_held_not_what_it_ends_with()
    {
        var report = Run(
            [Request(1, ClientSide.Buy, 1_005m), Request(2, ClientSide.Buy, 1_005m, seconds: 1), Request(3, ClientSide.Sell, 995m, seconds: 2), Request(4, ClientSide.Sell, 995m, seconds: 3)],
            Market(90, _ => 1_000));

        report.Trades.Count.ShouldBe(4);
        report.PeakDollarDelta.ShouldBe(60_000m);
        report.PeakVegaPerVolatilityPoint.ShouldBe(80m);
    }

    [Fact]
    public void The_same_requests_give_the_same_report_whatever_the_order_they_were_read_in()
    {
        ReplayedRequest[] requests = [.. Enumerable.Range(1, 20).Select(number => Request(number, number % 2 == 0 ? ClientSide.Buy : ClientSide.Sell, number % 2 == 0 ? 1_006m : 994m, seconds: number % 7))];
        var market = Market(120, second => 1_000 + (10 * Math.Sin(second)));

        var first = Run(requests, market);
        var again = Run([.. requests.Reverse()], [.. market.Reverse()]);

        first.Trades.Count.ShouldBeGreaterThan(5);
        again.Trades.Select(trade => (trade.Trade.TradeId, trade.Trade.Price, trade.Trade.ExecutedAt)).ShouldBe(first.Trades.Select(trade => (trade.Trade.TradeId, trade.Trade.Price, trade.Trade.ExecutedAt)));
        (again.EdgeInDollars, again.PeakDollarDelta, again.RefusedHits).ShouldBe((first.EdgeInDollars, first.PeakDollarDelta, first.RefusedHits));
    }

    [Fact]
    public void Without_a_request_there_is_no_hit_ratio_and_a_backtest_needs_time_to_advance()
    {
        var empty = Run([], Market(1, _ => 1_000));

        (empty.HitRatio, empty.EdgeInDollars, empty.PeakDollarDelta).ShouldBe((null, 0m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => Run([], [], OneTick with { RefreshInterval = TimeSpan.Zero }));
        Should.Throw<ArgumentOutOfRangeException>(() => Run([], [], OneTick with { ClientReaction = TimeSpan.FromSeconds(-1) }));
    }
}
