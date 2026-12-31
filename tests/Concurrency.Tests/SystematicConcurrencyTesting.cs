using Microsoft.Coyote;
using Microsoft.Coyote.SystematicTesting;

namespace Concurrency.Tests;

public enum ExplorationStrategy
{
    Random,
    Probabilistic,
}

public static class SystematicConcurrencyTesting
{
    public const string OneExplorationAtATime = "one exploration at a time";

    public const uint IterationsOfAChange = 300;

    public static ExplorationStrategy StrategyOf(string? configured) =>
        string.Equals(configured, "probabilistic", StringComparison.OrdinalIgnoreCase) ? ExplorationStrategy.Probabilistic : ExplorationStrategy.Random;

    public static Configuration ConfiguredFor(uint iterations, ExplorationStrategy strategy)
    {
        var configuration = Configuration.Create()
            .WithTestingIterations(iterations)
            .WithPartiallyControlledConcurrencyAllowed();
        return strategy == ExplorationStrategy.Probabilistic ? configuration.WithProbabilisticStrategy() : configuration.WithRandomStrategy();
    }

    public static uint ExplorationIterations(string? configured) =>
        uint.TryParse(configured, out var iterations) && iterations > 0 ? iterations : IterationsOfAChange;

    public static void ExploreInterleavings(Func<Task> scenario)
    {
        var configuration = ConfiguredFor(
            ExplorationIterations(Environment.GetEnvironmentVariable("CONCURRENCY_EXPLORATION_ITERATIONS")),
            StrategyOf(Environment.GetEnvironmentVariable("CONCURRENCY_EXPLORATION_STRATEGY")));
        using var engine = TestingEngine.Create(configuration, scenario);
        engine.Run();
        var report = engine.TestReport;
        report.NumOfFoundBugs.ShouldBe(0, string.Join(Environment.NewLine, report.BugReports));
        report.UncontrolledInvocations.ShouldBeEmpty("Coyote cannot explore interleavings around these calls");
        var verdict = report.GetVerdict();
        verdict.Status.ShouldBe(ExplorationStatus.Complete, verdict.ToString());
    }
}
