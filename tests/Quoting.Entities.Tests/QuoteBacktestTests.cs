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
        new(new Guid(number, 9, 9, new byte[8]), "client", QuotedStrategy.OfOneOption(option ?? Call), side, quantity, worstPrice, Open.AddSeconds(seconds));

    private static QuoteBacktestReport Run(IReadOnlyList<ReplayedRequest> requests, PricedInstant[] market, QuoteBacktestSettings? settings = null) =>
        QuoteBacktest.Run(requests, new Dictionary<Guid, IReadOnlyList<PricedInstant>> { [Call.OptionId] = market }, settings ?? OneTick);

    [Fact]
    public void On_a_flat_market_the_desk_earns_its_half_spread_on_each_side_and_keeps_it_at_every_mark_out()
    {
        var report = Run([Request(1, ClientSide.Buy, 1_005m, quantity: 1m), Request(2, ClientSide.Sell, 995m, quantity: 1m)], Market(90, _ => 1_000));

        report.Trades.Select(trade => (trade.Trade.Side, trade.Trade.Price, trade.EdgeAgainstTheFair, trade.Trade.ExecutedAt))
            .ShouldBe([(ClientSide.Buy, 1_005m, 5m, Open), (ClientSide.Sell, 995m, 5m, Open)]);
        (report.HitRatio, report.PartialFills).ShouldBe((1m, 0));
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

    private static AutoPricingRule Rule(int halfSpread, string? tier = null, decimal minimumQuantity = 0m, int inventorySkew = 0, int vegaSkew = 0, double? minimumDelta = null) =>
        new(null, minimumQuantity, halfSpread, 0, MinimumAbsoluteDelta: minimumDelta, ClientTier: tier, MaximumInventorySkewInTicks: inventorySkew, MaximumVegaSkewInTicks: vegaSkew);

    private static QuoteBacktestSettings Under(DeskGreekLimits? greekLimits = null, DeskRiskLimits? riskLimits = null, TimeSpan inventoryRefresh = default, params AutoPricingRule[] rules) =>
        OneTick with
        {
            Desk = new QuoteBacktestDesk(
                new AutoPricingRules(rules),
                ClientTiers.None.With("gold-client", "Gold"),
                riskLimits ?? DeskRiskLimits.Default,
                greekLimits ?? DeskGreekLimits.Default,
                inventoryRefresh),
        };

    [Fact]
    public void Each_request_is_priced_by_the_rule_of_its_client_tier_its_size_and_its_delta()
    {
        ReplayedRequest[] requests =
        [
            Request(1, ClientSide.Buy, 2_000m) with { ClientId = "gold-client" },
            Request(2, ClientSide.Buy, 2_000m),
            Request(3, ClientSide.Buy, 2_000m, quantity: 10m),
        ];
        const decimal widenedForTenContracts = 20m;
        var rules = Under(rules: [Rule(2, tier: "Gold"), Rule(3), Rule(4, minimumQuantity: 10m)]);

        Run(requests, Market(90, _ => 1_000), rules).Trades.Select(trade => trade.Trade.Price).ShouldBe([1_010m, 1_015m, 1_020m + widenedForTenContracts]);
        var byDelta = Under(rules: [Rule(3), Rule(6, minimumDelta: 0.4)]);
        Run([requests[1]], Market(90, _ => 1_000), byDelta).Trades.ShouldHaveSingleItem().Trade.Price.ShouldBe(1_030m);
        Run([requests[1]], Market(90, _ => 1_000, delta: -0.3), byDelta).Trades.ShouldHaveSingleItem().Trade.Price.ShouldBe(1_015m);
        Run([requests[1]], Market(90, _ => 1_000, delta: double.NaN), byDelta).Trades.ShouldHaveSingleItem().Trade.Price.ShouldBe(1_015m);
    }

    [Fact]
    public void The_desk_leans_against_what_the_earlier_trades_left_it_with()
    {
        var limits = new DeskGreekLimits(60_000m, 1_000_000m, 1_000_000m);
        ReplayedRequest[] twoBuyers = [Request(1, ClientSide.Buy, 2_000m), Request(2, ClientSide.Buy, 2_000m, seconds: 1)];

        var leaning = Run(twoBuyers, Market(90, _ => 1_000), Under(limits, rules: Rule(1, inventorySkew: 4)));
        var leaningOnVega = Run(twoBuyers, Market(90, _ => 1_000), Under(new DeskGreekLimits(1_000_000m, 80m, 80m), rules: Rule(1, vegaSkew: 4)));
        var flat = Run(twoBuyers, Market(90, _ => 1_000), Under(limits, rules: Rule(1)));

        flat.Trades.Select(trade => trade.Trade.Price).ShouldBe([1_005m, 1_005m]);
        leaning.Trades.Select(trade => trade.Trade.Price).ShouldBe([1_005m, 1_020m]);
        leaningOnVega.Trades.Select(trade => trade.Trade.Price).ShouldBe([1_005m, 1_020m]);
    }

    [Fact]
    public void A_request_reads_the_desk_inventory_again_only_after_the_refresh_interval()
    {
        ReplayedRequest[] requests = [Request(1, ClientSide.Buy, 2_000m, seconds: 1), Request(2, ClientSide.Buy, 1_005m, seconds: 0, quantity: 1m)];
        var market = Market(90, second => second < 3 ? 1_010 : 1_000);
        QuoteBacktestReport RefreshedEvery(int seconds) => Run(
            requests, market, Under(new DeskGreekLimits(60_000m, 1_000_000m, 1_000_000m), inventoryRefresh: TimeSpan.FromSeconds(seconds), rules: Rule(1, inventorySkew: 4)));

        RefreshedEvery(60).Trades.Select(trade => (trade.Trade.RequestId, trade.Trade.Price)).ShouldBe([(requests[0].RequestId, 1_015m), (requests[1].RequestId, 1_005m)]);
        RefreshedEvery(2).Trades.ShouldHaveSingleItem().Trade.RequestId.ShouldBe(requests[0].RequestId);
    }

    [Fact]
    public void A_hit_beyond_a_risk_limit_is_refused_once_counted_and_never_booked()
    {
        ReplayedRequest[] requests = [Request(1, ClientSide.Buy, 1_005m), Request(2, ClientSide.Buy, 1_005m, seconds: 1), Request(3, ClientSide.Sell, 995m, seconds: 2)];

        var delta = Run(requests, Market(90, _ => 1_000), Under(new DeskGreekLimits(30_000m, 1_000_000m, 1_000_000m), rules: Rule(1)));
        var vega = Run(requests, Market(90, _ => 1_000), Under(new DeskGreekLimits(1_000_000m, 40m, 40m), rules: Rule(1)));
        var premium = Run(requests, Market(90, _ => 1_000), Under(riskLimits: DeskRiskLimits.Default with { MaximumPremiumPerTrade = 1_000m }, rules: Rule(1)));

        delta.Trades.Select(trade => trade.Trade.RequestId).ShouldBe([requests[0].RequestId, requests[2].RequestId]);
        (delta.RiskRefusals[RiskRefusal.NetDeltaTooLarge], delta.RefusedHits, delta.PeakDollarDelta).ShouldBe((1, 0, 30_000m));
        vega.RiskRefusals.ShouldBe(new Dictionary<RiskRefusal, int> { [RiskRefusal.NetVegaTooLarge] = 1 });
        premium.RiskRefusals.ShouldBe(new Dictionary<RiskRefusal, int> { [RiskRefusal.PremiumTooLarge] = 2 });
        premium.Trades.ShouldHaveSingleItem().Trade.Side.ShouldBe(ClientSide.Sell);
    }

    [Fact]
    public void The_edge_and_the_mark_outs_count_every_contract_of_a_trade()
    {
        var report = Run([Request(1, ClientSide.Buy, 1_010m, quantity: 2m)], Market(90, _ => 1_000));

        report.Trades.ShouldHaveSingleItem().EdgeAgainstTheFair.ShouldBe(10m);
        report.EdgeInDollars.ShouldBe(20m);
        report.MarkOutInDollarsByHorizon[1_000].ShouldBe(20m);
    }

    [Fact]
    public void A_seller_never_trades_below_the_worst_price_it_accepts() =>
        Run([Request(1, ClientSide.Sell, 996m)], Market(90, _ => 1_000)).Trades.ShouldBeEmpty();

    [Fact]
    public void A_request_keeps_the_rule_of_the_delta_it_started_with()
    {
        PricedInstant[] market = [.. Market(4, _ => 1_000), .. Enumerable.Range(5, 86).Select(second => Priced(second, 990, delta: 0.3))];

        Run([Request(1, ClientSide.Buy, 1_010m)], market, Under(rules: [Rule(3), Rule(6, minimumDelta: 0.4)])).Trades.ShouldBeEmpty();
        Run([Request(1, ClientSide.Buy, 1_010m, seconds: 5)], market, Under(rules: [Rule(3), Rule(6, minimumDelta: 0.4)])).Trades.ShouldHaveSingleItem().Trade.Price.ShouldBe(1_005m);
    }

    [Fact]
    public void The_peak_dollar_delta_is_the_one_of_the_underlying_the_desk_held_most()
    {
        var ether = new QuotedOption(new Guid(3, 0, 0, new byte[8]), "ETH", new DateOnly(2026, 12, 25), 60_000, QuotedRight.Call);
        var market = Market(90, _ => 1_000);

        var report = QuoteBacktest.Run(
            [Request(1, ClientSide.Buy, 1_005m), Request(2, ClientSide.Buy, 1_005m), Request(3, ClientSide.Buy, 1_005m, seconds: 1, option: ether)],
            new Dictionary<Guid, IReadOnlyList<PricedInstant>> { [Call.OptionId] = market, [ether.OptionId] = market },
            OneTick);

        report.PeakDollarDelta.ShouldBe(60_000m);
        report.PeakVegaPerVolatilityPoint.ShouldBe(120m);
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

    private static readonly QuotedOption HigherCall = new(new Guid(4, 0, 0, new byte[8]), "BTC", new DateOnly(2026, 12, 25), 64_000, QuotedRight.Call);

    private static readonly QuotedStrategy BullSpread = QuotedStrategy.Of("Bull spread", [new StrategyLeg(Call, 1, ClientSide.Buy), new StrategyLeg(HigherCall, 1, ClientSide.Sell)]);

    private static ReplayedRequest SpreadRequest(ClientSide side, decimal worstPrice, decimal quantity = 1m) => Request(1, side, worstPrice, quantity: quantity) with { Strategy = BullSpread };

    private static QuoteBacktestReport RunSpread(ReplayedRequest request, PricedInstant[] lower, PricedInstant[] higher, QuoteBacktestSettings? settings = null) =>
        QuoteBacktest.Run([request], new Dictionary<Guid, IReadOnlyList<PricedInstant>> { [Call.OptionId] = lower, [HigherCall.OptionId] = higher }, settings ?? OneTick);

    [Fact]
    public void A_package_is_quoted_at_one_price_and_measured_against_the_value_of_all_its_legs()
    {
        var bought = RunSpread(SpreadRequest(ClientSide.Buy, 610m), Market(90, second => 1_000 + second), Market(90, _ => 400, delta: 0.2));
        var sold = RunSpread(SpreadRequest(ClientSide.Sell, 590m), Market(90, _ => 1_000), Market(90, _ => 400, delta: 0.2));

        var trade = bought.Trades.ShouldHaveSingleItem();
        (trade.Trade.Price, trade.EdgeAgainstTheFair).ShouldBe((610m, 10m));
        trade.MarkOuts.Select(point => (point.HorizonInMilliseconds, point.PackageMid, point.DeskMarkOutPerPackage)).ShouldBe([(1_000L, 601m, 9m), (10_000L, 610m, 0m), (60_000L, 660m, -50m)]);
        (bought.PeakDollarDelta, bought.PeakVegaPerVolatilityPoint).ShouldBe((18_000m, 0m));
        sold.Trades.ShouldHaveSingleItem().Trade.Price.ShouldBe(590m);
    }

    [Fact]
    public void A_package_waits_for_every_leg_and_its_mark_out_stops_with_the_first_leg_that_ends()
    {
        var late = RunSpread(SpreadRequest(ClientSide.Buy, 610m), Market(90, _ => 1_000), [.. Market(90, _ => 400).Skip(5)]);
        var shorter = RunSpread(SpreadRequest(ClientSide.Buy, 610m), Market(90, _ => 1_000), Market(10, _ => 400));
        var missing = RunSpread(SpreadRequest(ClientSide.Buy, 610m), Market(90, _ => 1_000), []);

        late.Trades.ShouldHaveSingleItem().Trade.ExecutedAt.ShouldBe(Open.AddSeconds(5));
        shorter.MarkOutInDollarsByHorizon.Keys.Order().ShouldBe([1_000L, 10_000L]);
        missing.Trades.ShouldBeEmpty();
    }

    [Fact]
    public void A_package_never_follows_a_rule_made_for_the_delta_of_one_option()
    {
        var rules = Under(rules: [Rule(3), Rule(6, minimumDelta: 0.1)]);

        RunSpread(SpreadRequest(ClientSide.Buy, 2_000m), Market(90, _ => 1_000), Market(90, _ => 400, delta: 0.2), rules).Trades.ShouldHaveSingleItem().Trade.Price.ShouldBe(630m);
    }

    [Fact]
    public void A_client_who_takes_a_part_trades_what_the_limits_allow_and_another_one_nothing()
    {
        var limits = Under(new DeskGreekLimits(100_000m, 1_000_000m, 1_000_000m), rules: Rule(1));
        var whole = Request(1, ClientSide.Buy, 2_000m, quantity: 10m);

        var refused = Run([whole], Market(90, _ => 1_000), limits);
        var part = Run([whole with { TakesAPart = true }], Market(90, _ => 1_000), limits);

        (refused.Trades.Count, refused.PartialFills, refused.RiskRefusals[RiskRefusal.NetDeltaTooLarge]).ShouldBe((0, 0, 1));
        var trade = part.Trades.ShouldHaveSingleItem().Trade;
        (trade.Quantity, trade.ExecutedAt).ShouldBe((3m, Open.AddMilliseconds(250)));
        (part.PartialFills, part.PeakDollarDelta, part.RiskRefusals[RiskRefusal.NetDeltaTooLarge]).ShouldBe((1, 90_000m, 1));
    }

    [Fact]
    public void The_part_offered_is_the_smallest_every_limit_allows_and_none_is_offered_under_one_step()
    {
        var whole = Request(1, ClientSide.Buy, 2_000m, quantity: 10m) with { TakesAPart = true };
        QuoteBacktestReport WithPremiumOf(decimal maximum) => Run(
            [whole], Market(90, _ => 1_000), Under(new DeskGreekLimits(100_000m, 1_000_000m, 1_000_000m), DeskRiskLimits.Default with { MaximumPremiumPerTrade = maximum }, rules: Rule(1)));

        WithPremiumOf(2_500m).Trades.ShouldHaveSingleItem().Trade.Quantity.ShouldBe(2m);
        WithPremiumOf(5_000m).Trades.ShouldHaveSingleItem().Trade.Quantity.ShouldBe(3m);
        var none = WithPremiumOf(900m);
        (none.Trades.Count, none.PartialFills, none.RiskRefusals[RiskRefusal.PremiumTooLarge]).ShouldBe((0, 0, 1));
    }

    [Fact]
    public void A_client_beyond_its_open_requests_or_the_largest_quantity_is_refused_at_the_door()
    {
        var oneAtATime = Under(riskLimits: DeskRiskLimits.Default with { MaximumOpenStreamsPerClient = 1 }, rules: Rule(1));
        ReplayedRequest[] requests =
        [
            Request(1, ClientSide.Buy, 1m),
            Request(2, ClientSide.Buy, 1_005m, seconds: 1),
            Request(3, ClientSide.Buy, 1_005m, seconds: 1) with { ClientId = "another" },
            Request(4, ClientSide.Buy, 1_005m, seconds: 2) with { ClientId = "another" },
            Request(5, ClientSide.Buy, 1_005m, seconds: 30),
        ];

        var report = Run(requests, Market(90, _ => 1_000), oneAtATime);
        var tooLarge = RunSpread(SpreadRequest(ClientSide.Buy, 1m, 6m), Market(90, _ => 1_000), Market(90, _ => 400), Under(riskLimits: DeskRiskLimits.Default with { MaximumQuantity = 11m }, rules: Rule(1)));

        report.Trades.Select(trade => trade.Trade.RequestId).ShouldBe([requests[2].RequestId, requests[3].RequestId, requests[4].RequestId]);
        report.RiskRefusals.ShouldBe(new Dictionary<RiskRefusal, int> { [RiskRefusal.TooManyOpenStreams] = 1 });
        tooLarge.RiskRefusals.ShouldBe(new Dictionary<RiskRefusal, int> { [RiskRefusal.QuantityTooLarge] = 1 });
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
