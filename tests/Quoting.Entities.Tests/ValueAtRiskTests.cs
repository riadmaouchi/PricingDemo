namespace Quoting.Entities.Tests;

public class ValueAtRiskTests
{
    private static readonly DateOnly FirstDay = new(2025, 1, 1);

    private static DateOnly[] Days(int count) => [.. Enumerable.Range(0, count).Select(FirstDay.AddDays)];

    [Fact]
    public void The_value_at_risk_is_the_loss_exceeded_on_one_day_in_twenty_and_one_in_a_hundred()
    {
        decimal[] profitAndLoss = [.. Enumerable.Range(1, 1_000).Select(rank => rank - 501m)];

        var risk = ValueAtRisk.Of(Days(1_000), [profitAndLoss]).ShouldNotBeNull();

        risk.Days.ShouldBe(1_000);
        risk.At95Percent.ShouldBe(451m);
        risk.At99Percent.ShouldBe(491m);
        risk.ExpectedShortfall.ShouldBe(495.5m);
        risk.WorstDays.Select(day => day.ProfitAndLoss).ShouldBe([-500m, -499m, -498m, -497m, -496m]);
        risk.WorstDays[0].Day.ShouldBe(FirstDay);
    }

    [Fact]
    public void The_days_beyond_a_level_are_rounded_up_so_that_the_risk_is_never_read_on_fewer_days()
    {
        decimal[] profitAndLoss = [.. Enumerable.Range(1, 250).Select(rank => (decimal)-rank)];

        var risk = ValueAtRisk.Of(Days(250), [profitAndLoss]).ShouldNotBeNull();

        risk.At95Percent.ShouldBe(238m);
        risk.At99Percent.ShouldBe(248m);
        risk.ExpectedShortfall.ShouldBe(249m);
    }

    [Fact]
    public void Underlyings_are_added_day_by_day_so_that_one_can_make_up_for_the_other()
    {
        decimal[] bitcoin = [.. Enumerable.Range(0, 300).Select(day => day % 2 == 0 ? -100m : 100m)];
        decimal[] ether = [.. bitcoin.Select(amount => -amount)];
        decimal[] halfTheEther = [.. ether.Select(amount => amount / 2)];

        var both = ValueAtRisk.Of(Days(300), [bitcoin, ether]).ShouldNotBeNull();

        both.At99Percent.ShouldBe(0m);
        both.WorstDays.ShouldBeEmpty();
        ValueAtRisk.Of(Days(300), [bitcoin, halfTheEther]).ShouldNotBeNull().At99Percent.ShouldBe(50m);
        ValueAtRisk.Of(Days(300), [bitcoin]).ShouldNotBeNull().At99Percent.ShouldBe(100m);
    }

    [Fact]
    public void A_book_that_gains_every_day_has_no_value_at_risk()
    {
        var risk = ValueAtRisk.Of(Days(250), [[.. Enumerable.Repeat(3m, 250)]]).ShouldNotBeNull();

        (risk.At95Percent, risk.At99Percent, risk.ExpectedShortfall).ShouldBe((0m, 0m, 0m));
    }

    [Fact]
    public void Too_short_a_history_gives_no_figure() =>
        ValueAtRisk.Of(Days(249), [[.. Enumerable.Repeat(-3m, 249)]]).ShouldBeNull();

    [Fact]
    public void Moves_are_read_from_one_day_to_the_next_whatever_the_order_received()
    {
        var moves = MarketHistoryMoves.DayByDay([new(FirstDay.AddDays(1), 110, 55), new(FirstDay, 100, 50), new(FirstDay.AddDays(2), 99, 60), new(FirstDay, 1, 1)]);

        moves.Select(move => move.Day).ShouldBe([FirstDay.AddDays(1), FirstDay.AddDays(2)]);
        moves[0].Move.SpotMoveInPercent.ShouldBe(10, 1e-9);
        moves[0].Move.VolatilityMoveInPoints.ShouldBe(5);
        moves[1].Move.SpotMoveInPercent.ShouldBe(-10, 1e-9);
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(-1, 50)]
    [InlineData(double.NaN, 50)]
    [InlineData(100, 0)]
    [InlineData(100, double.PositiveInfinity)]
    public void A_missing_or_unusable_day_never_makes_a_move_over_two_days(double spot, double volatility) =>
        MarketHistoryMoves.DayByDay([new(FirstDay, 100, 50), new(FirstDay.AddDays(1), spot, volatility), new(FirstDay.AddDays(2), 130, 70)]).ShouldBeEmpty();

    [Fact]
    public void Only_the_days_known_for_every_underlying_are_compared()
    {
        static MarketDayMove On(int day) => new(FirstDay.AddDays(day), new MarketMove(1, 1));

        MarketHistoryMoves.DaysKnownForAll([[On(3), On(1), On(2)], [On(2), On(3), On(4)]]).ShouldBe([FirstDay.AddDays(2), FirstDay.AddDays(3)]);
        MarketHistoryMoves.DaysKnownForAll([]).ShouldBeEmpty();
    }
}
