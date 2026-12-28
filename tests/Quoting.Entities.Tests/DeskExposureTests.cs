namespace Quoting.Entities.Tests;

public sealed class DeskExposureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly DateOnly January = new(2027, 1, 29);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);
    private static readonly QuotedOption JanuaryCall60 = new(Guid.NewGuid(), "BTC", January, 60_000m, QuotedRight.Call);
    private static readonly DeskGreekLimits Limits = new(1_000_000m, 10_000m, 10_000m);

    private static OptionPricingInputs Valued(double delta, double vega) =>
        new(3_000, 5m, ScreenMarket.None, new PricingConditions(0.5, vega, 60_400, 60_000, 1, "Smile", "PutCallParity", Delta: delta));

    private static QuoteStream Streaming(QuotedStrategy strategy, decimal quantity, Dictionary<Guid, OptionPricingInputs> inputs)
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", strategy, quantity, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(inputs, Now);
        return stream;
    }

    [Fact]
    public void The_desk_takes_the_other_side_of_a_client_buying_a_call()
    {
        var stream = Streaming(QuotedStrategy.OfOneOption(Call60), 3m, new() { [Call60.OptionId] = Valued(0.5, 6_000) });

        stream.DeskGreeksOf(ClientSide.Buy).ShouldBe([new ChainGreeks("BTC", Christmas, -90_000m, -180m)]);
        stream.DeskGreeksOf(ClientSide.Sell).ShouldBe([new ChainGreeks("BTC", Christmas, 90_000m, 180m)]);
    }

    [Fact]
    public void The_desk_carries_and_hedges_the_units_of_the_contracts_it_trades()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 3m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2), hedgesDelta: true) { ContractMultiplier = 100m };
        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [Call60.OptionId] = Valued(0.5, 6_000) }, Now);

        stream.DeskGreeksOf(ClientSide.Buy)[0].ShouldBe(new ChainGreeks("BTC", Christmas, -9_000_000m, -18_000m));
        stream.DeskGreeksOf(ClientSide.Sell)[0].ShouldBe(new ChainGreeks("BTC", Christmas, 9_000_000m, 18_000m));
        stream.DeltaHedgeOf(ClientSide.Buy, 3m).ShouldBe(new PackageDeltaHedge("BTC", HedgeSide.Sell, 150m, 60_000m));
    }

    [Fact]
    public void A_spread_nets_its_legs_by_ratio_and_direction_and_a_calendar_keeps_each_expiry_apart()
    {
        var spread = QuotedStrategy.Of("Call spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 2, ClientSide.Sell)]);
        var calendar = QuotedStrategy.Of("Calendar", [new StrategyLeg(Call60, 1, ClientSide.Sell), new StrategyLeg(JanuaryCall60, 1, ClientSide.Buy)]);

        Streaming(spread, 1m, new() { [Call60.OptionId] = Valued(0.5, 6_000), [Call65.OptionId] = Valued(0.3, 5_000) })
            .DeskGreeksOf(ClientSide.Buy)
            .ShouldBe([new ChainGreeks("BTC", Christmas, -(0.5m * 60_000) + (2 * 0.3m * 60_000), -60m + 100m)]);
        Streaming(calendar, 1m, new() { [Call60.OptionId] = Valued(0.5, 6_000), [JanuaryCall60.OptionId] = Valued(0.52, 9_000) })
            .DeskGreeksOf(ClientSide.Buy)
            .ShouldBe([new ChainGreeks("BTC", Christmas, 30_000m, 60m), new ChainGreeks("BTC", January, -31_200m, -90m)]);
    }

    [Fact]
    public void A_leg_without_greeks_adds_nothing()
    {
        Streaming(QuotedStrategy.OfOneOption(Call60), 2m, []).DeskGreeksOf(ClientSide.Buy).ShouldBe([new ChainGreeks("BTC", Christmas, 0m, 0m)]);
    }

    [Fact]
    public void Books_and_releases_trades_per_chain_and_adds_them_up_per_underlying()
    {
        var exposure = new DeskExposure();

        exposure.Book([new ChainGreeks("BTC", Christmas, 100m, 10m), new ChainGreeks("ETH", Christmas, -50m, 5m)]);
        exposure.Book([new ChainGreeks("BTC", January, 20m, 1m)]);

        exposure.ByUnderlying().ShouldBe([new UnderlyingExposure("BTC", 120m, 11m), new UnderlyingExposure("ETH", -50m, 5m)]);
        exposure.NetVegaPerVolatilityPoint.ShouldBe(16m);

        exposure.Release([new ChainGreeks("ETH", Christmas, -50m, 5m)]);

        exposure.HeldChains().ShouldBe([new ChainGreeks("BTC", Christmas, 100m, 10m), new ChainGreeks("BTC", January, 20m, 1m)], ignoreOrder: true);
    }

    [Fact]
    public void Restores_the_chains_it_held()
    {
        var exposure = new DeskExposure([new ChainGreeks("BTC", Christmas, 100m, 10m), new ChainGreeks("BTC", Christmas, 50m, 5m)]);

        exposure.HeldChains().ShouldBe([new ChainGreeks("BTC", Christmas, 150m, 15m)]);
    }

    [Fact]
    public void Forgets_a_chain_from_eight_in_the_morning_of_its_expiry()
    {
        var exposure = new DeskExposure([new ChainGreeks("BTC", Christmas, 100m, 10m), new ChainGreeks("BTC", January, 20m, 1m)]);

        exposure.ForgetExpiredChains(new DateTimeOffset(2026, 12, 25, 7, 59, 59, TimeSpan.Zero));
        exposure.HeldChains().Count.ShouldBe(2);

        exposure.ForgetExpiredChains(new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero));
        exposure.HeldChains().ShouldBe([new ChainGreeks("BTC", January, 20m, 1m)]);
    }

    [Fact]
    public void Keeps_a_chain_until_the_expiry_time_of_its_own_product()
    {
        var close = new DateTimeOffset(2026, 12, 25, 21, 0, 0, TimeSpan.Zero);
        var exposure = new DeskExposure(
            [new ChainGreeks("BTC", Christmas, 100m, 10m), new ChainGreeks("SPX", Christmas, 20m, 1m)],
            (underlyingSymbol, _) => underlyingSymbol == "SPX" ? close : close.AddHours(-13));

        exposure.ForgetExpiredChains(close.AddSeconds(-1));
        exposure.HeldChains().ShouldBe([new ChainGreeks("SPX", Christmas, 20m, 1m)]);

        exposure.ForgetExpiredChains(close);
        exposure.HeldChains().ShouldBeEmpty();
    }

    [Fact]
    public void Refuses_a_trade_that_takes_the_net_dollar_delta_of_an_underlying_beyond_its_limit()
    {
        var exposure = new DeskExposure([new ChainGreeks("BTC", Christmas, 900_000m, 0m), new ChainGreeks("ETH", Christmas, 900_000m, 0m)]);

        exposure.RefusalOf([new ChainGreeks("BTC", January, 100_000m, 0m)], Limits).ShouldBeNull();
        exposure.RefusalOf([new ChainGreeks("BTC", January, 100_001m, 0m)], Limits).ShouldBe(RiskRefusal.NetDeltaTooLarge);
        exposure.RefusalOf([new ChainGreeks("SOL", January, -1_000_001m, 0m)], Limits).ShouldBe(RiskRefusal.NetDeltaTooLarge);
    }

    [Fact]
    public void Refuses_a_trade_that_takes_the_net_vega_of_the_desk_beyond_its_limit_whatever_the_underlying()
    {
        var exposure = new DeskExposure([new ChainGreeks("BTC", Christmas, 0m, 6_000m), new ChainGreeks("ETH", Christmas, 0m, 4_000m)]);

        exposure.RefusalOf([new ChainGreeks("SOL", January, 0m, 1m)], Limits).ShouldBe(RiskRefusal.NetVegaTooLarge);
        exposure.RefusalOf([new ChainGreeks("SOL", January, 0m, -20_001m)], Limits).ShouldBe(RiskRefusal.NetVegaTooLarge);
        exposure.RefusalOf([new ChainGreeks("SOL", January, 0m, -1m)], Limits).ShouldBeNull();
    }

    [Fact]
    public void Refuses_a_trade_that_takes_the_vega_of_one_expiry_beyond_its_limit_even_when_another_expiry_offsets_it()
    {
        var limits = new DeskGreekLimits(1_000_000m, 10_000m, 5_000m);
        var exposure = new DeskExposure([new ChainGreeks("BTC", Christmas, 0m, 4_000m), new ChainGreeks("BTC", January, 0m, -4_000m)]);

        exposure.RefusalOf([new ChainGreeks("BTC", Christmas, 0m, 1_000m)], limits).ShouldBeNull();
        exposure.RefusalOf([new ChainGreeks("BTC", Christmas, 0m, 1_001m)], limits).ShouldBe(RiskRefusal.ExpiryVegaTooLarge);
        exposure.RefusalOf([new ChainGreeks("BTC", Christmas, 0m, 600m), new ChainGreeks("BTC", Christmas, 0m, 600m)], limits).ShouldBe(RiskRefusal.ExpiryVegaTooLarge);
        exposure.RefusalOf([new ChainGreeks("BTC", January, 0m, -1_001m), new ChainGreeks("BTC", Christmas, 0m, 10m)], limits).ShouldBe(RiskRefusal.ExpiryVegaTooLarge);
        exposure.RefusalOf([new ChainGreeks("ETH", Christmas, 0m, 5_000m)], limits).ShouldBeNull();
        new DeskExposure([new ChainGreeks("BTC", Christmas, 0m, 8_000m)]).RefusalOf([new ChainGreeks("BTC", Christmas, 0m, -1m)], limits).ShouldBeNull();
    }

    [Fact]
    public void The_share_a_client_may_trade_stops_at_the_vega_limit_of_the_fullest_expiry()
    {
        var limits = new DeskGreekLimits(1_000_000m, 10_000m, 5_000m);
        var exposure = new DeskExposure([new ChainGreeks("BTC", Christmas, 0m, 4_000m), new ChainGreeks("BTC", January, 0m, -4_000m)]);

        exposure.AcceptableShareOf([new ChainGreeks("BTC", Christmas, 0m, 4_000m), new ChainGreeks("BTC", January, 0m, 100m)], limits).ShouldBe(0.25m);
        exposure.AcceptableShareOf([new ChainGreeks("BTC", January, 0m, 4_000m)], limits).ShouldBe(1m);
    }

    [Fact]
    public void Names_the_expiry_that_carries_the_most_vega_long_or_short_the_nearest_first()
    {
        new DeskExposure().ExpiryWithTheMostVega().ShouldBeNull();
        new DeskExposure([new ChainGreeks("BTC", DateOnly.MaxValue, 500m, 0m)]).ExpiryWithTheMostVega().ShouldBeNull();
        new DeskExposure([new ChainGreeks("BTC", January, 0m, 10m), new ChainGreeks("ETH", Christmas, 0m, -20m)]).ExpiryWithTheMostVega().ShouldBe(new ChainGreeks("ETH", Christmas, 0m, -20m));
        new DeskExposure([new ChainGreeks("BTC", January, 0m, 20m), new ChainGreeks("ETH", Christmas, 0m, -20m)]).ExpiryWithTheMostVega().ShouldBe(new ChainGreeks("ETH", Christmas, 0m, -20m));
    }

    [Fact]
    public void Always_accepts_a_trade_that_reduces_an_exposure_already_beyond_the_limit()
    {
        var exposure = new DeskExposure([new ChainGreeks("BTC", Christmas, 2_000_000m, 30_000m)]);

        exposure.RefusalOf([new ChainGreeks("BTC", Christmas, -500_000m, -5_000m)], Limits).ShouldBeNull();
        exposure.RefusalOf([new ChainGreeks("BTC", Christmas, 1m, 0m)], Limits).ShouldBe(RiskRefusal.NetDeltaTooLarge);
        exposure.RefusalOf([new ChainGreeks("BTC", Christmas, 0m, 1m)], Limits).ShouldBe(RiskRefusal.NetVegaTooLarge);
    }

    [Fact]
    public void The_default_limits_are_five_million_dollars_of_delta_per_underlying_a_quarter_million_of_vega_per_point_and_less_on_one_expiry()
    {
        DeskGreekLimits.Default.ShouldBe(new DeskGreekLimits(5_000_000m, 250_000m, 150_000m));
    }
}
