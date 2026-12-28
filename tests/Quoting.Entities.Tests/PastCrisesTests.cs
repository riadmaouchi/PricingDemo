namespace Quoting.Entities.Tests;

public class PastCrisesTests
{
    [Theory]
    [InlineData("BTC", 0, -27.28, 37.20)]
    [InlineData("BTC", 1, -34.42, 36.12)]
    [InlineData("BTC", 2, -19.22, 57.96)]
    [InlineData("ETH", 0, -44.28, 58.07)]
    [InlineData("ETH", 1, -39.84, 30.64)]
    [InlineData("ETH", 2, -23.43, 73.26)]
    public void Each_crisis_keeps_the_fall_of_the_spot_and_the_rise_of_the_volatility_of_its_days(string underlyingSymbol, int crisis, double spotMove, double volatilityMove)
    {
        var move = PastCrises.MovesOf(underlyingSymbol)[crisis];

        move.SpotMoveInPercent.ShouldBe(spotMove, 0.005);
        move.VolatilityMoveInPoints.ShouldBe(volatilityMove, 0.005);
    }

    [Fact]
    public void Every_underlying_with_a_crisis_has_a_move_for_each_of_them_and_the_others_have_none()
    {
        PastCrises.MovesOf("BTC").Count.ShouldBe(PastCrises.All.Count);
        PastCrises.MovesOf("ETH").Count.ShouldBe(PastCrises.All.Count);
        PastCrises.MovesOf("SOL").ShouldBeEmpty();
    }

    [Fact]
    public void The_crises_carry_the_names_the_desk_translates_and_the_days_they_were_read_on() =>
        PastCrises.All.ShouldBe(
        [
            new PastCrisis("CrashOfMay2021", new DateOnly(2021, 5, 15), new DateOnly(2021, 5, 22)),
            new PastCrisis("LendersOfJune2022", new DateOnly(2022, 6, 10), new DateOnly(2022, 6, 17)),
            new PastCrisis("ExchangeFailureOfNovember2022", new DateOnly(2022, 11, 6), new DateOnly(2022, 11, 9)),
        ]);

    [Fact]
    public void Underlyings_are_added_crisis_by_crisis_and_the_costliest_comes_first()
    {
        var replayed = PastCrises.ReplayedOn([[-10m, -50m, 5m], [-5m, 20m, -100m]]);

        replayed.ShouldBe(
        [
            new CrisisProfitAndLoss(PastCrises.All[2], -95m),
            new CrisisProfitAndLoss(PastCrises.All[1], -30m),
            new CrisisProfitAndLoss(PastCrises.All[0], -15m),
        ]);
    }

    [Fact]
    public void A_book_without_any_underlying_that_lived_a_crisis_replays_nothing() => PastCrises.ReplayedOn([]).ShouldBeEmpty();
}
