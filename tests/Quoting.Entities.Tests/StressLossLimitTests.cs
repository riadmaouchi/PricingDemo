using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public sealed class StressLossLimitTests
{
    private static readonly StressLossLimit Limit = new(1_000m);

    [Fact]
    public void The_worst_loss_is_the_largest_loss_of_the_moves_and_nothing_when_none_loses()
    {
        StressLossLimit.WorstLossOf([-200m, 50m, -700m]).ShouldBe(700m);
        StressLossLimit.WorstLossOf([10m, 0m]).ShouldBe(0m);
        StressLossLimit.WorstLossOf([]).ShouldBe(0m);
        StressLossLimit.Default.MaximumLoss.ShouldBe(5_000_000m);
    }

    [Fact]
    public void A_trade_is_refused_once_it_takes_the_worst_loss_beyond_the_limit()
    {
        Limit.RefusalOf([-600m, 0m], [-400m, 0m]).ShouldBeNull();
        Limit.RefusalOf([-600m, 0m], [-400.01m, 0m]).ShouldBe(RiskRefusal.StressLossTooLarge);
        Limit.RefusalOf([-600m, 0m], [0m, -1_001m]).ShouldBe(RiskRefusal.StressLossTooLarge);
    }

    [Fact]
    public void A_desk_already_beyond_its_limit_takes_only_trades_that_do_not_deepen_its_worst_loss()
    {
        decimal[] beyond = [-3_000m, 100m];

        Limit.RefusalOf(beyond, [500m, -900m]).ShouldBeNull();
        Limit.RefusalOf(beyond, [0m, -3_100m]).ShouldBeNull();
        Limit.RefusalOf(beyond, [-1m, 5_000m]).ShouldBe(RiskRefusal.StressLossTooLarge);
        Limit.RefusalOf(beyond, [500m, -3_101m]).ShouldBe(RiskRefusal.StressLossTooLarge);
    }

    [Fact]
    public void The_acceptable_share_is_the_largest_one_every_move_allows()
    {
        Limit.AcceptableShareOf([-600m, 200m], [-800m, -1_600m]).ShouldBe(0.5m);
        Limit.AcceptableShareOf([-600m, 200m], [-100m, -4_800m]).ShouldBe(0.25m);
        Limit.AcceptableShareOf([-600m, 200m], [-400m, 900m]).ShouldBe(1m);
        Limit.AcceptableShareOf([-3_000m, 0m], [-1m, 0m]).ShouldBe(0m);
        Limit.AcceptableShareOf([0m, 0m], [0m, 0m]).ShouldBe(1m);
    }

    [Property]
    public bool The_acceptable_share_of_a_trade_is_never_refused(int[] held, int[] traded)
    {
        var moves = Math.Min(held.Length, traded.Length);
        decimal[] before = [.. held.Take(moves).Select(amount => (decimal)amount)];
        decimal[] trade = [.. traded.Take(moves).Select(amount => (decimal)amount)];
        var share = decimal.Round(Limit.AcceptableShareOf(before, trade), 6, MidpointRounding.ToZero);

        return share is >= 0m and <= 1m
            && Limit.RefusalOf(before, [.. trade.Select(amount => amount * share)]) is null
            && (Limit.RefusalOf(before, trade) is null) == (Limit.AcceptableShareOf(before, trade) == 1m);
    }
}
