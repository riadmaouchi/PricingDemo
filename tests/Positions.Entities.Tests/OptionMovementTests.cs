namespace Positions.Entities.Tests;

public sealed class OptionMovementTests
{
    private static readonly PositionedOption Call = new(Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 90_000m, OptionRight.Call);

    [Fact]
    public void An_option_held_all_day_earns_the_move_of_its_price()
    {
        new OptionMovement(Call, 2m, 2m, 0m).ResultBetween(100m, 130m).ShouldBe(60m);
        new OptionMovement(Call, -2m, -2m, 0m).ResultBetween(100m, 130m).ShouldBe(-60m);
    }

    [Fact]
    public void An_option_bought_during_the_day_earns_its_value_less_what_was_paid()
    {
        new OptionMovement(Call, 0m, 3m, 270m).ResultBetween(null, 100m).ShouldBe(30m);
    }

    [Fact]
    public void An_option_closed_during_the_day_needs_no_price_at_the_end()
    {
        new OptionMovement(Call, 2m, 0m, -250m).ResultBetween(100m, null).ShouldBe(50m);
    }

    [Fact]
    public void An_option_opened_and_closed_during_the_day_needs_no_price_at_all()
    {
        new OptionMovement(Call, 0m, 0m, -40m).ResultBetween(null, null).ShouldBe(40m);
    }

    [Fact]
    public void A_missing_price_of_an_option_held_then_leaves_it_not_measured()
    {
        new OptionMovement(Call, 1m, 0m, -250m).ResultBetween(null, 100m).ShouldBeNull();
        new OptionMovement(Call, 0m, 1m, 250m).ResultBetween(100m, null).ShouldBeNull();
    }

    [Fact]
    public void The_multiplier_of_the_contract_applies_to_the_value_and_to_what_was_paid()
    {
        new OptionMovement(Call with { ContractMultiplier = 100m }, 1m, 2m, 12m).ResultBetween(10m, 15m).ShouldBe(800m);
    }

    [Fact]
    public void The_result_of_a_day_is_the_sum_of_the_results_of_its_parts()
    {
        var morning = new OptionMovement(Call, 2m, 5m, 330m).ResultBetween(100m, 120m);
        var afternoon = new OptionMovement(Call, 5m, 1m, -500m).ResultBetween(120m, 90m);

        new OptionMovement(Call, 2m, 1m, -170m).ResultBetween(100m, 90m).ShouldBe(morning + afternoon);
    }

    [Fact]
    public void The_result_is_told_per_underlying_with_the_options_left_out_counted()
    {
        UnderlyingResult.Of([("ETH", 5m), ("BTC", 10m), ("BTC", null), ("BTC", -4m), ("SOL", null)]).ShouldBe(
        [
            new UnderlyingResult("BTC", 6m, 2, 1),
            new UnderlyingResult("ETH", 5m, 1, 0),
            new UnderlyingResult("SOL", null, 0, 1),
        ]);
    }

    [Fact]
    public void A_period_ends_after_it_starts_and_lasts_at_most_31_days()
    {
        var morning = new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero);

        UnderlyingResult.IsPeriod(morning, morning.AddTicks(1)).ShouldBeTrue();
        UnderlyingResult.IsPeriod(morning, morning.AddDays(31)).ShouldBeTrue();
        UnderlyingResult.IsPeriod(morning, morning).ShouldBeFalse();
        UnderlyingResult.IsPeriod(morning, morning.AddDays(31).AddTicks(1)).ShouldBeFalse();
    }
}
