namespace Concurrency.Tests;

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
}
