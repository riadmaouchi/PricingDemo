using Gateway.QuoteRequests;
using Quoting.Contracts;

namespace Gateway.Tests;

public sealed class QuoteStreamMessageTests
{
    private static readonly DateTimeOffset ValuedAt = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    private static QuoteStreamView View() =>
        new(Guid.NewGuid(), "client-1", Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, "Call", 10m, "Streaming", "Automatic", 2, 0,
            3_590m, 3_615m, 1, ValuedAt.AddSeconds(2), 3_601.3, 5m, ValuedAt.AddMinutes(2), null, null, 2, 1, 3_600m, 3_620m,
            null, [], "Option", []);

    private static AutoPricingRuleMessage RuleFor(string? underlyingSymbol, string minimumQuantity) =>
        new(underlyingSymbol, minimumQuantity, 2, -1, 3, 0.1, 0.9);

    [Fact]
    public void A_client_with_a_redistribution_licence_sees_both_sides_of_the_screen_and_the_size_ticks()
    {
        var message = View().ToClientMessage(showsVenueQuotes: true);

        (message.ScreenBid, message.ScreenAsk, message.SizeTicksOnBid, message.SizeTicksOnAsk).ShouldBe(("3600", "3620", 2, 1));
    }

    [Fact]
    public void A_theoretical_value_the_engine_could_not_compute_is_sent_as_zero()
    {
        (View() with { TheoreticalValue = double.NaN }).ToMessage().TheoreticalValue.ShouldBe(0);
        View().ToMessage().TheoreticalValue.ShouldBe(3_601.3);
    }

    [Fact]
    public void The_desk_reads_the_name_the_client_signed_in_with_and_each_leg_with_its_own_expiry()
    {
        var calendarLeg = new StrategyLegRequest(Guid.NewGuid(), 62_000m, "Put", 2, "Sell", new DateOnly(2027, 1, 29));
        var view = View() with { ClientName = "Acme Capital", Legs = [calendarLeg, calendarLeg with { ExpiryDate = null }] };

        var message = view.ToDeskMessage();

        message.ClientName.ShouldBe("Acme Capital");
        message.Legs.ShouldBe([
            new StrategyLegMessage(calendarLeg.OptionId, "62000", "Put", 2, "Sell", "2027-01-29"),
            new StrategyLegMessage(calendarLeg.OptionId, "62000", "Put", 2, "Sell"),
        ]);
        View().ToDeskMessage().ClientName.ShouldBeNull();
    }

    [Fact]
    public void The_desk_reads_the_carry_a_leg_was_priced_with_and_the_calibrated_one_when_none_is_known()
    {
        var legs = new LegPricingView[]
        {
            new(Guid.NewGuid(), 3_621.3, 0.52, 1_000, 60_400, 60_000, 7, "Smile", "PutCallParity"),
            new(Guid.NewGuid(), 1_210.4, 0.55, 800, 60_400, 60_000, 7, null, null),
        };

        var pricedWith = (View() with { PricedWith = legs }).ToDeskMessage().DeskPricing.ShouldNotBeNull().PricedWith;

        pricedWith.Select(leg => (leg.VolatilitySource, leg.CarrySource)).ShouldBe([("Smile", "PutCallParity"), ("Parameters", "Parameters")]);
    }

    [Fact]
    public void A_delta_hedged_request_tells_the_client_and_the_desk_and_its_trade_shows_the_hedge_leg()
    {
        var hedged = View() with { HedgesDelta = true };
        var traded = hedged with { Status = "Accepted", TradeSide = "Buy", TradePrice = 3_612m, DeltaHedge = new DeltaHedgeView("Sell", 0.5m, 60_000m) };

        hedged.ToClientMessage(showsVenueQuotes: false).HedgesDelta.ShouldBeTrue();
        hedged.ToDeskMessage().DeltaHedge.ShouldBeNull();
        traded.ToClientMessage(showsVenueQuotes: false).DeltaHedge.ShouldBe(new DeltaHedgeMessage("Sell", "0.5", "60000"));
        traded.ToDeskMessage().DeltaHedge.ShouldBe(new DeltaHedgeMessage("Sell", "0.5", "60000"));
        View().ToDeskMessage().HedgesDelta.ShouldBeFalse();
    }

    [Fact]
    public void The_leg_prices_of_a_package_priced_by_leg_reach_the_desk_only()
    {
        var leg = Guid.NewGuid();
        var priced = View() with { ManualLegQuotes = [new LegQuoteLine(leg, 2_980m, 3_020.5m)] };

        priced.ToDeskMessage().ManualLegQuotes.ShouldBe([new LegQuoteMessage(leg, "2980", "3020.5")]);
        priced.ToClientMessage(showsVenueQuotes: true).ManualLegQuotes.ShouldBeNull();
        View().ToDeskMessage().ManualLegQuotes.ShouldBeNull();
    }

    [Fact]
    public void A_traded_option_tells_the_screen_mid_it_was_priced_against_to_the_desk_and_to_a_licensed_client_only()
    {
        var leg = new LegPricingView(Guid.NewGuid(), 3_601.3, 0.52, 1_000, 60_400, 60_000, 7, "Smile", null, ScreenBid: 3_590m, ScreenAsk: 3_620m);
        var traded = View() with { Status = "Accepted", TradeSide = "Buy", TradePrice = 3_612m, PricedWith = [leg] };

        traded.ToDeskMessage().ScreenMidAtTrade.ShouldBe("3605");
        traded.ToDeskMessage().DeskPricing.ShouldNotBeNull().PricedWith[0].ShouldSatisfyAllConditions(
            pricedLeg => pricedLeg.ScreenBid.ShouldBe("3590"),
            pricedLeg => pricedLeg.ScreenAsk.ShouldBe("3620"));
        traded.ToClientMessage(showsVenueQuotes: true).ScreenMidAtTrade.ShouldBe("3605");
        traded.ToClientMessage(showsVenueQuotes: false).ScreenMidAtTrade.ShouldBeNull();
        (traded with { TradePrice = null }).ToDeskMessage().ScreenMidAtTrade.ShouldBeNull();
        (traded with { PricedWith = [leg with { ScreenAsk = null }] }).ToDeskMessage().ScreenMidAtTrade.ShouldBeNull();
        (traded with { PricedWith = [leg, leg] }).ToDeskMessage().ScreenMidAtTrade.ShouldBeNull();
    }

    [Fact]
    public void A_client_without_a_redistribution_licence_sees_neither_side_of_the_screen_nor_the_size_ticks()
    {
        var message = View().ToClientMessage(showsVenueQuotes: false);

        (message.ScreenBid, message.ScreenAsk, message.SizeTicksOnBid, message.SizeTicksOnAsk).ShouldBe((null, null, 0, 0));
    }

    [Fact]
    public void A_single_leg_package_traded_tells_the_screen_mid_like_the_option_itself()
    {
        var leg = new LegPricingView(Guid.NewGuid(), 3_601.3, 0.52, 1_000, 60_400, 60_000, 7, "Smile", null, ScreenBid: 3_590m, ScreenAsk: 3_620m);
        var singleLeg = new StrategyLegRequest(leg.OptionId, 60_000m, "Call", 1, "Buy");
        var traded = View() with { Status = "Accepted", TradeSide = "Buy", TradePrice = 3_612m, PricedWith = [leg], Legs = [singleLeg] };

        traded.ToDeskMessage().ScreenMidAtTrade.ShouldBe("3605");
    }

    [Fact]
    public void Automatic_pricing_rules_saved_before_client_tiers_existed_read_as_no_tier_at_all()
    {
        var saved = new AutoPricingRulesView([], IsFromConfiguration: true, ChangedBy: null, ChangedAt: null);

        AutoPricingRulesMessage.Of(saved).ClientTiers.ShouldBeEmpty();
        AutoPricingRulesMessage.Of(saved with { ClientTiers = [new ClientTierLine("client-1", "Gold")] }).ClientTiers
            .ShouldBe([new ClientTierMessage("client-1", "Gold")]);
    }

    [Fact]
    public void Automatic_pricing_rules_are_read_only_when_every_rule_is_present_and_its_quantity_is_a_number()
    {
        var lines = AutoPricingRuleMessage.ToLines([RuleFor("BTC", "2.5"), RuleFor(null, "10")]).ShouldNotBeNull();

        lines.Select(line => (line.UnderlyingSymbol, line.MinimumQuantity)).ShouldBe([("BTC", 2.5m), (null, 10m)]);
        lines[0].ShouldBe(new AutoPricingRuleLine("BTC", 2.5m, 2, -1, 3, 0.1, 0.9));
        AutoPricingRuleMessage.ToLines([RuleFor("BTC", "2.5"), null]).ShouldBeNull();
        AutoPricingRuleMessage.ToLines([null]).ShouldBeNull();
        AutoPricingRuleMessage.ToLines(null).ShouldBeNull();
        AutoPricingRuleMessage.ToLines([RuleFor("BTC", "two")]).ShouldBeNull();
        AutoPricingRuleMessage.ToLines([]).ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    public void A_rule_keeps_its_leans_and_its_widening_around_events_both_ways()
    {
        var rule = RuleFor("BTC", "1") with { MaximumInventorySkewInTicks = 6, MaximumVegaSkewInTicks = 4, EventWideningInTicks = 5 };

        var line = AutoPricingRuleMessage.ToLines([rule]).ShouldNotBeNull().Single();

        (line.MaximumInventorySkewInTicks, line.MaximumVegaSkewInTicks, line.EventWideningInTicks).ShouldBe((6, 4, 5));
        AutoPricingRuleMessage.Of(line).ShouldBe(rule);
    }

    [Fact]
    public void A_desk_without_any_exposure_yet_sends_an_empty_exposure_and_its_limits_as_invariant_text()
    {
        var message = DeskQuotingMessage.Of(new DeskQuotingStatus(false, null, null, null, null, 1.5m, 5_000_000m, 250_000.5m), "sub-1", "alice");

        message.Exposure.ShouldBeEmpty();
        (message.NetVegaPerVolatilityPoint, message.MaximumNetDollarDeltaPerUnderlying, message.MaximumNetVegaPerVolatilityPoint).ShouldBe(("1.5", "5000000", "250000.5"));
    }

    [Fact]
    public void Only_the_desk_reads_the_last_look_of_a_request_its_settings_and_each_hit_in_invariant_text()
    {
        var lastLook = new LastLookView(
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(10),
            [
                new LastLookHitLine(ValuedAt, "Buy", 1, 3_615m, 2, 3_610.5m, "AcceptedAtABetterPrice", 4.5m, null),
                new LastLookHitLine(ValuedAt.AddSeconds(1), "Sell", 2, 3_590m, null, null, "Refused", null, "MarketDataStale"),
            ]);
        var view = View() with { LastLook = lastLook };

        var sent = view.ToDeskMessage().LastLook.ShouldNotBeNull();
        (sent.QuoteValidityMilliseconds, sent.MarketDataToleranceMilliseconds).ShouldBe((2_000L, 10_000L));
        sent.Hits.ShouldBe([
            new LastLookHitMessage(ValuedAt.ToUnixTimeMilliseconds(), "Buy", 1, "3615", 2, "3610.5", "AcceptedAtABetterPrice", "4.5", null),
            new LastLookHitMessage(ValuedAt.AddSeconds(1).ToUnixTimeMilliseconds(), "Sell", 2, "3590", null, null, "Refused", null, "MarketDataStale"),
        ]);
        view.ToMessage().LastLook.ShouldBeNull();
        view.ToClientMessage(showsVenueQuotes: true).LastLook.ShouldBeNull();
        View().ToDeskMessage().LastLook.ShouldBeNull();
    }

    [Fact]
    public void A_client_is_sent_what_the_client_may_do_and_the_desk_what_the_trader_may_do()
    {
        var view = View() with { ClientActions = ["Hit", "Cancel"], TraderActions = ["Pull", "Reject"] };

        view.ToClientMessage(showsVenueQuotes: false).Actions.ShouldBe(["Hit", "Cancel"]);
        view.ToDeskMessage().Actions.ShouldBe(["Pull", "Reject"]);
        View().ToClientMessage(showsVenueQuotes: false).Actions.ShouldBeEmpty();
        (View() with { HandledBy = "alice" }).ToDeskMessage().HandledBy.ShouldBe("alice");
        (View() with { HandledBy = "alice" }).ToClientMessage(showsVenueQuotes: false).HandledBy.ShouldBeNull();
        View().ToDeskMessage().Actions.ShouldBeEmpty();
    }
}
