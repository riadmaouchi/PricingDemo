using Microsoft.Extensions.Time.Testing;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class DeskRiskTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Tomorrow = new(2026, 12, 30);
    private static readonly Guid Option = Guid.NewGuid();
    private static readonly DeskLimits Limits = new(new DeskGreekLimits(1_000m, 100m, 100m), new StressLossLimit(500m));

    private readonly FakeTimeProvider clock = new(Now);

    private DeskRisk RiskHolding(params DeskChainGreeks[] held) =>
        new(held, new HedgeLedger(DateTimeOffset.MinValue, []), (_, expiryDate) => expiryDate == DateOnly.MaxValue ? DateTimeOffset.MaxValue : new DateTimeOffset(expiryDate.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero), clock);

    private static DeskChainGreeks OptionTrade(decimal units, double changePerUnit = -10, decimal dollarDelta = 50m, decimal vega = 5m) =>
        new("BTC", Tomorrow, dollarDelta, vega, [new DeskHeldUnits(Option, units, [.. StressGrid.Default.ListMoves().Select(_ => changePerUnit)])]);

    private static DeskChainGreeks UnderlyingTrade(decimal units, decimal price) =>
        new("BTC", DeskHedge.HeldWithoutExpiry, units * price, 0m, [new DeskHeldUnits(HeldUnits.Underlying, units, [.. StressGrid.Default.ListMoves().Select(_ => 0d)])]);

    [Fact]
    public void A_trade_booked_then_released_leaves_nothing_held()
    {
        var risk = RiskHolding();

        risk.Book([OptionTrade(10m)]);

        var held = risk.HeldChains().ShouldHaveSingleItem();
        (held.DollarDelta, held.VegaPerVolatilityPoint, held.HeldUnits!.Single().Units).ShouldBe((50m, 5m, 10m));
        risk.NetVegaPerVolatilityPoint.ShouldBe(5m);
        risk.ExposureByUnderlying().ShouldBe([new DeskUnderlyingExposure("BTC", 50m, 5m)]);
        risk.ExpiryWithTheMostVega().ShouldBe(new DeskExpiryVega("BTC", Tomorrow, 5m));

        risk.Release([OptionTrade(10m)]);

        risk.HeldChains().ShouldBeEmpty();
        risk.ExpiryWithTheMostVega().ShouldBeNull();
    }

    [Fact]
    public void A_trade_is_refused_for_its_greeks_first_then_for_the_loss_under_stress()
    {
        var risk = RiskHolding();

        risk.RefusalOf([OptionTrade(50m)], Limits).ShouldBeNull();
        risk.RefusalOf([OptionTrade(51m)], Limits).ShouldBe(RiskRefusal.StressLossTooLarge);
        risk.RefusalOf([OptionTrade(51m, dollarDelta: 1_001m)], Limits).ShouldBe(RiskRefusal.NetDeltaTooLarge);
    }

    [Fact]
    public void The_acceptable_share_is_the_smallest_of_the_greeks_and_of_the_stress()
    {
        var risk = RiskHolding();

        risk.AcceptableShareOf([OptionTrade(100m)], Limits).ShouldBe(0.5m);
        risk.AcceptableShareOf([OptionTrade(100m, dollarDelta: 4_000m)], Limits).ShouldBe(0.25m);
        risk.AcceptableShareOf([OptionTrade(10m)], Limits).ShouldBe(1m);
    }

    [Fact]
    public void The_worst_loss_reads_the_shocks_of_what_is_held_and_the_nearest_expiry_is_told()
    {
        var risk = RiskHolding(new DeskChainGreeks("BTC", Tomorrow, 0m, 0m, [new DeskHeldUnits(Option, 3m)]));
        double[] measured = [.. StressGrid.Default.ListMoves().Select(_ => -100d)];

        risk.LearnShocks([new UnitShockLine("BTC", Option, measured)]);
        risk.ForgetShocksOfWhatIsNoLongerHeld();

        risk.WorstStressLoss.ShouldBe(300m);
        risk.LargestNearExpiryLoss(NearExpiryWatch.Default).ShouldBe(new DeskNearExpiryLoss("BTC", Tomorrow, 300m));
    }

    [Fact]
    public void An_expired_chain_is_no_longer_held()
    {
        var risk = RiskHolding(OptionTrade(10m));
        clock.SetUtcNow(new DateTimeOffset(2026, 12, 30, 8, 0, 0, TimeSpan.Zero));

        risk.ForgetExpiredChains();

        risk.HeldChains().ShouldBeEmpty();
        risk.NetVegaPerVolatilityPoint.ShouldBe(0m);
    }

    [Fact]
    public void The_result_of_the_hedges_counts_the_trades_on_the_underlying_and_the_fees()
    {
        var risk = RiskHolding(UnderlyingTrade(1m, 100m));
        var since = Now.AddHours(-1);
        risk.Book([UnderlyingTrade(2m, 100m)]);
        risk.Book(new DeskHedge(Guid.NewGuid(), "BTC", HedgeSide.Sell, 1m, 110m, "Simulated", Now, "alice"), 4m);
        var spots = new SpotHistoryReading([HedgeLedger.QuarterOf(since)], [90d], null, 120d);

        risk.UnderlyingsHedgedSince(since).ShouldBe(["BTC"]);
        risk.HedgeResultOf("BTC", since, spots).ShouldBe(new HedgeResultLine("BTC", 56m));
        risk.HedgeResultOf("ETH", since, spots).ShouldBe(new HedgeResultLine("ETH", null));
        risk.ListHedgeFlows().ShouldHaveSingleItem().Fees.ShouldBe(4m);
    }

    [Fact]
    public void Hedges_are_not_told_for_a_period_the_ledger_does_not_cover()
    {
        var risk = new DeskRisk([], new HedgeLedger(Now, []), (_, _) => DateTimeOffset.MaxValue, clock);

        risk.UnderlyingsHedgedSince(Now.AddHours(-1)).ShouldBeNull();
        risk.HedgeFlowsCompleteSince.ShouldBe(Now);
    }
}
