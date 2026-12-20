namespace Quoting.Entities.Tests;

public sealed class VolatilityShiftTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 65_000m, QuotedRight.Call);

    private static OptionPricingInputs Valued(double theoreticalValue, double vega, double modelVolatility = 0.5) =>
        new(theoreticalValue, 5m, ScreenMarket.None, new PricingConditions(modelVolatility, vega, 60_400, 60_000, 7, "Smile", "PutCallParity"));

    private static QuoteStream Stream() =>
        new(Guid.NewGuid(), "client-1", Call60, 1m, Now, streamLifetime: TimeSpan.FromMinutes(2), quoteValidity: TimeSpan.FromSeconds(2));

    [Fact]
    public void A_shift_the_engine_valued_exactly_takes_the_engine_value_instead_of_the_vega()
    {
        var inputs = Valued(3_601.3, vega: 1_000).WithExactShift(10, 3_755.4);

        var shifted = inputs.ShiftedBy(10);
        var otherShift = inputs.ShiftedBy(5);

        (shifted.TheoreticalValue, shifted.Conditions.ModelVolatility).ShouldBe((3_755.4, 0.6));
        otherShift.TheoreticalValue.ShouldBe(3_651.3, 1e-9);
        inputs.ShiftedBy(0).ShouldBe(inputs);
    }

    [Fact]
    public void An_engine_value_that_is_missing_or_negative_is_ignored()
    {
        var inputs = Valued(3_601.3, vega: 1_000);

        inputs.WithExactShift(10, double.NaN).ShouldBe(inputs);
        inputs.WithExactShift(10, -1).ShouldBe(inputs);
        inputs.WithExactShift(10, 0).ShiftedBy(10).TheoreticalValue.ShouldBe(0);
    }

    [Fact]
    public void A_request_quotes_its_shift_at_the_engine_value_when_the_engine_valued_it()
    {
        var stream = Stream();
        stream.ShiftVolatility(10, Now);

        var quote = stream.Reprice(Valued(3_601.3, vega: 1_000).WithExactShift(10, 3_755.4), Now.AddSeconds(1)).ShouldNotBeNull();

        quote.PricedWith.ShouldNotBeNull().ShouldHaveSingleItem().TheoreticalValue.ShouldBe(3_755.4);
    }

    [Fact]
    public void The_pricing_trace_of_a_leg_keeps_the_screen_market_it_was_priced_against_and_its_mid()
    {
        var inputs = Valued(3_601.3, vega: 1_000) with { Screen = new ScreenMarket(3_590m, 2m, 3_620m, 1m) };

        var quote = Stream().Reprice(inputs, Now.AddSeconds(1)).ShouldNotBeNull();

        var leg = quote.PricedWith.ShouldNotBeNull().ShouldHaveSingleItem();
        (leg.ScreenBid, leg.ScreenAsk, leg.ScreenMid).ShouldBe((3_590m, 3_620m, 3_605m));
        (LegPricingTrace.Of(Guid.NewGuid(), Valued(3_601.3, vega: 1_000)).ScreenMid).ShouldBeNull();
        (LegPricingTrace.Of(Guid.NewGuid(), inputs with { Screen = new ScreenMarket(3_590m, 2m, null, 0m) }).ScreenMid).ShouldBeNull();
    }

    [Fact]
    public void A_shift_given_the_engine_values_is_quoted_at_once_at_those_values()
    {
        var stream = Stream();
        stream.Reprice(Valued(3_601.3, vega: 1_000), Now);

        var shifted = stream.ShiftVolatility(10, Now.AddSeconds(1), "alice", new Dictionary<Guid, OptionPricingInputs> { [Call60.OptionId] = Valued(3_601.3, vega: 1_000).WithExactShift(10, 3_755.4) }).ShouldNotBeNull();

        shifted.PricedWith.ShouldNotBeNull().ShouldHaveSingleItem().TheoreticalValue.ShouldBe(3_755.4);
    }

    [Fact]
    public void Engine_values_for_legs_the_request_does_not_hold_are_ignored()
    {
        var stream = Stream();
        stream.Reprice(Valued(3_601.3, vega: 1_000), Now);

        var shifted = stream.ShiftVolatility(10, Now.AddSeconds(1), "alice", new Dictionary<Guid, OptionPricingInputs> { [Guid.NewGuid()] = Valued(1, vega: 1).WithExactShift(10, 2) }).ShouldNotBeNull();

        shifted.PricedWith.ShouldNotBeNull().ShouldHaveSingleItem().TheoreticalValue.ShouldBe(3_701.3, 1e-9);
    }

    [Fact]
    public void A_shift_reprices_the_option_by_its_vega_and_the_quote_says_what_it_was_priced_with()
    {
        var stream = Stream();
        stream.Reprice(Valued(3_601.3, vega: 1_000), Now);

        var shifted = stream.ShiftVolatility(2, Now.AddSeconds(1), "alice").ShouldNotBeNull();

        (shifted.Bid, shifted.Ask).ShouldBe((3_615m, 3_625m));
        shifted.VolatilityShift.ShouldBe(2);
        var leg = shifted.PricedWith.ShouldNotBeNull().ShouldHaveSingleItem();
        leg.ShouldBe(new LegPricingTrace(Call60.OptionId, 3_621.3, 0.52, 1_000, 60_400, 60_000, 7, "Smile", "PutCallParity"), new LegPricingTraceTolerance());
        stream.Decisions[^1].ShouldBe(new StreamDecision(Now.AddSeconds(1), "alice", StreamDecisionKind.VolatilityShifted, "volatility +2.0 pts"));
    }

    [Fact]
    public void The_shift_stays_on_every_later_market_update_until_the_trader_changes_it()
    {
        var stream = Stream();
        stream.Reprice(Valued(3_601.3, vega: 1_000), Now);
        stream.ShiftVolatility(-1.5, Now, "alice");

        var later = stream.Reprice(Valued(3_701.3, vega: 1_000), Now.AddSeconds(1)).ShouldNotBeNull();

        later.PricedWith.ShouldNotBeNull()[0].TheoreticalValue.ShouldBe(3_686.3, 1e-9);
        later.VolatilityShift.ShouldBe(-1.5);
    }

    [Fact]
    public void The_same_shift_twice_records_one_decision_and_a_shift_beyond_twenty_points_is_refused()
    {
        var stream = Stream();
        stream.Reprice(Valued(3_601.3, vega: 1_000), Now);
        stream.ShiftVolatility(1, Now, "alice");

        stream.ShiftVolatility(1, Now.AddSeconds(1), "alice").ShouldBeNull();

        stream.Decisions.Count(decision => decision.Kind == StreamDecisionKind.VolatilityShifted).ShouldBe(1);
        Should.Throw<ArgumentOutOfRangeException>(() => stream.ShiftVolatility(20.5, Now, "alice")).Message.ShouldContain("within 20 volatility points");
        Should.Throw<ArgumentOutOfRangeException>(() => stream.ShiftVolatility(double.NaN, Now, "alice"));
        stream.ShiftVolatility(-20, Now.AddSeconds(2), "alice").ShouldNotBeNull();
    }

    [Fact]
    public void A_settled_stream_refuses_any_shift()
    {
        var stream = Stream();
        stream.Reprice(Valued(3_601.3, vega: 1_000), Now);
        stream.Cancel(Now);

        stream.ShiftVolatility(1, Now.AddSeconds(1), "alice").ShouldBeNull();

        stream.VolatilityShift.ShouldBe(0);
    }

    [Fact]
    public void A_shift_never_prices_an_option_below_zero_and_needs_a_vega_to_move_it()
    {
        var stream = Stream();
        stream.Reprice(Valued(10, vega: 1_000), Now);

        stream.ShiftVolatility(-20, Now, "alice");

        stream.CurrentQuote?.PricedWith.ShouldNotBeNull()[0].TheoreticalValue.ShouldBe(0);
        new OptionPricingInputs(100, 5m, ScreenMarket.None).ShiftedBy(5).TheoreticalValue.ShouldBe(100);
        Valued(double.NaN, 1_000).ShiftedBy(5).TheoreticalValue.ShouldBe(double.NaN);
        Valued(100, double.NaN).ShiftedBy(5).ShouldBe(Valued(100, double.NaN));
    }

    [Fact]
    public void A_trade_keeps_the_shift_and_the_pricing_of_the_version_the_client_hit()
    {
        var stream = Stream();
        stream.Reprice(Valued(3_601.3, vega: 1_000), Now);
        var quote = stream.ShiftVolatility(2, Now, "alice").ShouldNotBeNull();

        var trade = stream.Accept(quote.Version, ClientSide.Buy, Guid.NewGuid(), Now.AddMilliseconds(500)).Trade.ShouldNotBeNull();

        trade.VolatilityShift.ShouldBe(2);
        trade.PricedWith.ShouldBe(quote.PricedWith);
    }

    [Fact]
    public void A_restored_stream_keeps_its_shift()
    {
        var stream = Stream();
        stream.Reprice(Valued(3_601.3, vega: 1_000), Now);
        stream.ShiftVolatility(3, Now, "alice");

        var restored = QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2));
        var quote = restored.Reprice(Valued(3_601.3, vega: 1_000), Now.AddSeconds(1)).ShouldNotBeNull();

        restored.VolatilityShift.ShouldBe(3);
        quote.PricedWith.ShouldNotBeNull()[0].TheoreticalValue.ShouldBe(3_631.3, 1e-9);
    }

    [Fact]
    public void A_strategy_shifts_every_leg_by_its_own_vega_and_traces_each_leg()
    {
        var spread = QuotedStrategy.Of("Call spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", spread, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var legs = new Dictionary<Guid, OptionPricingInputs>
        {
            [Call60.OptionId] = Valued(3_600, vega: 1_000),
            [Call65.OptionId] = Valued(1_600, vega: 800, modelVolatility: 0.48),
        };
        stream.Reprice(legs, Now);

        var shifted = stream.ShiftVolatility(2, Now, "alice").ShouldNotBeNull();

        var traces = shifted.PricedWith.ShouldNotBeNull();
        traces.Select(trace => trace.OptionId).ShouldBe([Call60.OptionId, Call65.OptionId]);
        traces[0].TheoreticalValue.ShouldBe(3_620, 1e-9);
        traces[1].TheoreticalValue.ShouldBe(1_616, 1e-9);
        traces[1].ModelVolatility.ShouldBe(0.50, 1e-12);
    }

    private sealed class LegPricingTraceTolerance : IEqualityComparer<LegPricingTrace>
    {
        public bool Equals(LegPricingTrace left, LegPricingTrace right) =>
            left with { TheoreticalValue = 0, ModelVolatility = 0 } == right with { TheoreticalValue = 0, ModelVolatility = 0 }
            && Math.Abs(left.TheoreticalValue - right.TheoreticalValue) < 1e-9
            && Math.Abs(left.ModelVolatility - right.ModelVolatility) < 1e-12;

        public int GetHashCode(LegPricingTrace trace) => trace.OptionId.GetHashCode();
    }
}
