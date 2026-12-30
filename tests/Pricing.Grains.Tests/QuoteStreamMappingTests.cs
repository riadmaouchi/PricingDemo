using System.Text.Json;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class QuoteStreamMappingTests
{
    private static readonly DateOnly Expiry = new(2026, 12, 25);

    private static OptionTheoreticalValueLine Line(OptionRightCode right = OptionRightCode.Call) =>
        new(Guid.NewGuid(), right, 60_000, 3_000, 0.5, 0.0001, 70, -90, 30,
            2_990, 3_010, double.NaN, double.NaN, double.NaN, double.NaN, 5, 1.5, 2.5, 0.5);

    private static OptionChainTheoreticalValuesUpdate Update() =>
        new("BTC", Expiry, 7, new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero), 60_100, new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero),
            4, IsSpotStale: true, IsExpired: true, OptionTheoreticalValueColumns.Of([]), 0.5, 60_400, "Smile", "PutCallParity", DeskMarksVersion: 3);

    private static StreamRequest Request(string right) =>
        new("client-1", Guid.NewGuid(), " btc ", Expiry, 60_000m, right, 1m);

    [Fact]
    public void A_request_reads_its_right_whatever_its_case_and_takes_a_call_for_anything_else()
    {
        Request("put").ToQuotedOption().Right.ShouldBe(QuotedRight.Put);
        Request("Call").ToQuotedOption().Right.ShouldBe(QuotedRight.Call);
        Request("Put").ToQuotedOption().UnderlyingSymbol.ShouldBe("BTC");
    }

    [Fact]
    public void A_package_names_itself_and_reads_the_right_and_side_of_each_leg()
    {
        var request = Request("Call") with
        {
            Legs =
            [
                new StrategyLegRequest(Guid.NewGuid(), 60_000m, "PUT", 1, "buy"),
                new StrategyLegRequest(Guid.NewGuid(), 62_000m, "Call", 2, "Sell", new DateOnly(2027, 1, 29)),
            ],
        };

        var strategy = request.ToQuotedStrategy();

        strategy.Name.ShouldBe("Strategy");
        strategy.Legs.Select(leg => (leg.Option.Right, leg.Direction, leg.Option.ExpiryDate))
            .ShouldBe([(QuotedRight.Put, ClientSide.Buy, Expiry), (QuotedRight.Call, ClientSide.Sell, new DateOnly(2027, 1, 29))]);
        Should.Throw<ArgumentException>(() => (request with { Legs = [request.Legs![0], request.Legs[1] with { Direction = "Hold" }] }).ToQuotedStrategy())
            .Message.ShouldStartWith("Leg direction Hold is neither Buy nor Sell.");
    }

    [Fact]
    public void A_rule_for_every_underlying_has_no_symbol_and_a_rule_for_one_keeps_it_trimmed()
    {
        QuoteStreamMapping.ToEntity(new AutoPricingRuleLine("  ", 1m, 2, 0)).UnderlyingSymbol.ShouldBeNull();
        QuoteStreamMapping.ToEntity(new AutoPricingRuleLine(" BTC ", 1m, 2, 0)).UnderlyingSymbol.ShouldBe("BTC");
    }

    [Fact]
    public void A_line_read_alone_is_fresh_and_unversioned_and_a_line_of_an_update_keeps_its_freshness()
    {
        var alone = Line().ToPricingInputs();
        var ofTheUpdate = Line().ToPricingInputs(Update());

        (alone.Conditions.DeskMarksVersion, alone.Conditions.ValuedAt, alone.Conditions.IsSpotStale, alone.Conditions.IsExpired)
            .ShouldBe((0L, default(DateTimeOffset), false, false));
        (ofTheUpdate.Conditions.DeskMarksVersion, ofTheUpdate.Conditions.ValuedAt, ofTheUpdate.Conditions.IsSpotStale, ofTheUpdate.Conditions.IsExpired)
            .ShouldBe((3L, new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero), true, true));
    }

    [Fact]
    public void A_screen_side_is_a_positive_price_and_an_amount_never_goes_below_zero()
    {
        Line().ToPricingInputs().Screen.ShouldBe(new ScreenMarket(2_990m, 1.5m, 3_010m, 2.5m));
        (Line() with { BidPrice = 0, AskPrice = double.NaN, BidAmount = -1, AskAmount = double.NaN }).ToPricingInputs().Screen
            .ShouldBe(new ScreenMarket(null, 0m, null, 0m));
        (Line() with { BidPrice = -5, TickSize = -1 }).ToPricingInputs().Screen.Bid.ShouldBeNull();
        (Line() with { TickSize = -1 }).ToPricingInputs().TickSize.ShouldBe(0m);
        (Line() with { TickSize = 0 }).ToPricingInputs().TickSize.ShouldBe(0m);
    }

    [Fact]
    public void A_listed_line_tells_its_right_and_a_side_is_read_only_when_it_is_buy_or_sell()
    {
        Line(OptionRightCode.Put).ToListedTerms().Right.ShouldBe(QuotedRight.Put);
        Line().ToListedTerms().Right.ShouldBe(QuotedRight.Call);
        QuoteStreamMapping.TryParseSide("sell", out var side).ShouldBeTrue();
        side.ShouldBe(ClientSide.Sell);
        QuoteStreamMapping.TryParseSide("7", out _).ShouldBeFalse();
    }

    [Fact]
    public void A_settled_request_archives_the_screen_mid_its_trade_was_priced_against()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var inputs = new OptionPricingInputs(3_000, 5m, new ScreenMarket(2_990m, 1m, 3_010m, 1m), new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", MarketTheoreticalValue: 3_000, Delta: 0.5));
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", option, 1m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [option.OptionId] = inputs }, now);
        var unsettled = stream.Snapshot().ToSettledEvent(now);

        stream.Accept(stream.CurrentQuote!.Value.Version, ClientSide.Buy, Guid.NewGuid(), now);

        stream.Snapshot().ToSettledEvent(now).ScreenMidAtTrade.ShouldBe(3_000m);
        unsettled.ScreenMidAtTrade.ShouldBeNull();
        (unsettled.LastBid, unsettled.LastAsk).ShouldBe((2_995m, 3_005m));
    }

    [Fact]
    public void A_request_settled_before_any_price_archives_none()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", option, 1m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Cancel(now);

        var settled = stream.Snapshot().ToSettledEvent(now);

        (settled.LastBid, settled.LastAsk).ShouldBe((null, null));
    }

    [Fact]
    public void A_request_traded_in_part_is_shown_and_archived_at_the_quantity_traded()
    {
        var now = new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var inputs = new OptionPricingInputs(3_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", MarketTheoreticalValue: 3_000, Delta: 0.5));
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", option, 10m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [option.OptionId] = inputs }, now);
        var asked = stream.ToView(inputs);

        stream.Accept(stream.CurrentQuote!.Value.Version, ClientSide.Buy, seenPrice: null, Guid.NewGuid(), now, quantity: 4m).IsAccepted.ShouldBeTrue();

        var traded = stream.ToView(inputs);
        stream.Snapshot().ToSettledEvent(now).Quantity.ShouldBe(4m);
        (asked.Quantity, traded.Quantity).ShouldBe((10m, 4m));
        traded.DeskDollarDeltaIfClientBuys.ShouldBe(asked.DeskDollarDeltaIfClientBuys * 4 / 10);
        traded.DeskVegaIfClientBuys.ShouldBe(asked.DeskVegaIfClientBuys * 4 / 10);
    }

    [Theory]
    [InlineData(0.5, -30_000)]
    [InlineData(double.NaN, null)]
    public void A_settled_request_archives_the_delta_its_trade_left_to_the_desk_as_the_journal_reads_it_back(double delta, int? deskDollarDelta)
    {
        var now = new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var inputs = new OptionPricingInputs(3_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", MarketTheoreticalValue: 3_000, Delta: delta));
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", option, 2m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [option.OptionId] = inputs }, now);
        stream.Accept(stream.CurrentQuote!.Value.Version, ClientSide.Buy, Guid.NewGuid(), now);

        var journaled = JsonSerializer.Deserialize<QuoteStreamSnapshot>(JsonSerializer.Serialize(stream.Snapshot(), QuoteStreamJournal.Wire), QuoteStreamJournal.Wire)!;

        journaled.ToSettledEvent(now).DeskDollarDeltaPerPackage.ShouldBe(deskDollarDelta);
    }

    [Fact]
    public void A_delta_hedged_request_says_so_and_its_trade_shows_the_hedge_leg_the_journal_reads_back()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var inputs = new OptionPricingInputs(3_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", MarketTheoreticalValue: 3_000, Delta: 0.5));
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", option, 2m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2), hedgesDelta: true);
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [option.OptionId] = inputs }, now);

        var quoting = stream.ToView(inputs);
        stream.Accept(stream.CurrentQuote!.Value.Version, ClientSide.Buy, Guid.NewGuid(), now);
        var traded = stream.ToView(inputs);

        quoting.HedgesDelta.ShouldBeTrue();
        quoting.DeltaHedge.ShouldBeNull();
        quoting.DeskDollarDeltaIfClientBuys.ShouldBe(0m);
        traded.DeltaHedge.ShouldBe(new DeltaHedgeView("Sell", 1m, 60_000m));
        var journaled = JsonSerializer.Deserialize<QuoteStreamSnapshot>(JsonSerializer.Serialize(stream.Snapshot(), QuoteStreamJournal.Wire), QuoteStreamJournal.Wire)!;
        journaled.HedgesDelta.ShouldBeTrue();
        journaled.Trade!.DeltaHedge.ShouldBe(new PackageDeltaHedge("BTC", HedgeSide.Sell, 1m, 60_000m));
    }

    [Fact]
    public void A_request_journaled_before_hedges_existed_reads_back_unhedged()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var json = JsonSerializer.Serialize(new QuoteStream(Guid.NewGuid(), "client-1", option, 2m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2)).Snapshot(), QuoteStreamJournal.Wire)
            .Replace(",\"hedgesDelta\":false", "", StringComparison.Ordinal);

        json.ShouldNotContain("hedgesDelta");
        JsonSerializer.Deserialize<QuoteStreamSnapshot>(json, QuoteStreamJournal.Wire)!.HedgesDelta.ShouldBeFalse();
    }

    [Fact]
    public void A_request_journaled_before_contract_sizes_existed_reads_back_with_contracts_of_one_unit()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var json = JsonSerializer.Serialize(new QuoteStream(Guid.NewGuid(), "client-1", option, 2m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2)).Snapshot(), QuoteStreamJournal.Wire);
        var journaledEarlier = json.Replace(",\"contractMultiplier\":1", "", StringComparison.Ordinal);

        journaledEarlier.ShouldNotContain("contractMultiplier");
        journaledEarlier.Length.ShouldBeLessThan(json.Length);
        JsonSerializer.Deserialize<QuoteStreamSnapshot>(journaledEarlier, QuoteStreamJournal.Wire)!.ContractMultiplier.ShouldBe(1m);
    }

    [Fact]
    public void A_traded_request_keeps_showing_what_its_trade_was_priced_with()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var inputs = new OptionPricingInputs(3_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", MarketTheoreticalValue: 3_000, Delta: 0.5));
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", option, 1m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [option.OptionId] = inputs }, now);

        stream.Accept(stream.CurrentQuote!.Value.Version, ClientSide.Buy, Guid.NewGuid(), now);

        stream.ToView(inputs).PricedWith.ShouldNotBeNull().ShouldHaveSingleItem().TheoreticalValue.ShouldBe(3_000);
    }

    [Fact]
    public void A_calendar_bought_by_the_client_adds_the_vega_the_desk_sells_on_each_expiry()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var near = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var far = new QuotedOption(Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 60_000m, QuotedRight.Call);
        var conditions = new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", MarketTheoreticalValue: 3_000, Delta: 0.5);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", QuotedStrategy.Of("Calendar", [new StrategyLeg(near, 1, ClientSide.Buy), new StrategyLeg(far, 1, ClientSide.Buy)]), 1m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var inputs = new OptionPricingInputs(3_000, 5m, ScreenMarket.None, conditions);
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [near.OptionId] = inputs, [far.OptionId] = inputs }, now);

        var view = stream.ToView(inputs);

        stream.DeskGreeksOf(ClientSide.Buy).Count.ShouldBe(2);
        view.DeskVegaIfClientBuys.ShouldBe(stream.DeskGreeksOf(ClientSide.Buy).Sum(chain => chain.VegaPerVolatilityPoint));
        view.DeskVegaIfClientBuys.ShouldBe(2 * stream.DeskGreeksOf(ClientSide.Buy)[0].VegaPerVolatilityPoint);
        view.DeskVegaIfClientBuys.ShouldBeLessThan(0m);
    }

    [Fact]
    public void A_package_priced_by_leg_shows_its_leg_prices_to_the_desk()
    {
        var now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var low = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 60_000m, QuotedRight.Call);
        var high = new QuotedOption(Guid.NewGuid(), "BTC", Expiry, 65_000m, QuotedRight.Call);
        var conditions = new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", MarketTheoreticalValue: 3_000, Delta: 0.5);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", QuotedStrategy.Of("Call spread", [new StrategyLeg(low, 1, ClientSide.Buy), new StrategyLeg(high, 1, ClientSide.Sell)]), 1m, now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [low.OptionId] = new(3_000, 5m, ScreenMarket.None, conditions), [high.OptionId] = new(1_200, 5m, ScreenMarket.None, conditions) }, now);

        stream.PriceByLeg([new LegQuote(low.OptionId, 2_980m, 3_020m), new LegQuote(high.OptionId, 1_190m, 1_215m)], now);

        stream.ToView(new OptionPricingInputs(1_800, 5m, ScreenMarket.None, conditions)).ManualLegQuotes
            .ShouldBe([new LegQuoteLine(low.OptionId, 2_980m, 3_020m), new LegQuoteLine(high.OptionId, 1_190m, 1_215m)]);
    }
}
