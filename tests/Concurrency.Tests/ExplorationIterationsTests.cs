namespace Concurrency.Tests;

[Collection(SystematicConcurrencyTesting.OneExplorationAtATime)]
public sealed class ExplorationIterationsTests
{
    [Theory]
    [InlineData(null, 300u)]
    [InlineData("", 300u)]
    [InlineData("0", 300u)]
    [InlineData("many", 300u)]
    [InlineData("3000", 3000u)]
    public void A_change_explores_300_interleavings_and_the_weekly_run_explores_what_it_asks_for(string? configured, uint expected) =>
        SystematicConcurrencyTesting.ExplorationIterations(configured).ShouldBe(expected);

    [Theory]
    [InlineData(null, ExplorationStrategy.Random)]
    [InlineData("", ExplorationStrategy.Random)]
    [InlineData("random", ExplorationStrategy.Random)]
    [InlineData("probabilistic", ExplorationStrategy.Probabilistic)]
    [InlineData("Probabilistic", ExplorationStrategy.Probabilistic)]
    public void A_change_explores_at_random_and_the_weekly_run_may_ask_for_the_probabilistic_strategy(string? configured, ExplorationStrategy expected) =>
        SystematicConcurrencyTesting.StrategyOf(configured).ShouldBe(expected);

    [Fact]
    public void The_configuration_carries_the_iterations_asked_for()
    {
        SystematicConcurrencyTesting.ConfiguredFor(3_000, ExplorationStrategy.Probabilistic).TestingIterations.ShouldBe(3_000u);
        SystematicConcurrencyTesting.ConfiguredFor(300, ExplorationStrategy.Random).TestingIterations.ShouldBe(300u);
    }

    [Fact]
    public void A_scenario_in_which_nothing_runs_at_the_same_time_proves_nothing() =>
        Should.Throw<ShouldAssertException>(() => SystematicConcurrencyTesting.ExploreInterleavings(() => Task.CompletedTask))
            .Message.ShouldContain("NoSchedulingDecisions");
}
