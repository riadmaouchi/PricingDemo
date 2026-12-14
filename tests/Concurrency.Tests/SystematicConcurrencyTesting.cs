using Microsoft.Coyote;
using Microsoft.Coyote.SystematicTesting;

namespace Concurrency.Tests;

public static class SystematicConcurrencyTesting
{
    public const uint IterationsOfAChange = 300;

    public static uint ExplorationIterations(string? configured) =>
        uint.TryParse(configured, out var iterations) && iterations > 0 ? iterations : IterationsOfAChange;

    public static void ExploreInterleavings(Func<Task> scenario)
    {
        var configuration = Configuration.Create()
            .WithTestingIterations(ExplorationIterations(Environment.GetEnvironmentVariable("CONCURRENCY_EXPLORATION_ITERATIONS")))
            .WithPartiallyControlledConcurrencyAllowed()
            .WithPotentialDeadlocksReportedAsBugs(false);
        using var engine = TestingEngine.Create(configuration, scenario);
        engine.Run();
        var report = engine.TestReport;
        report.NumOfFoundBugs.ShouldBe(0, string.Join(Environment.NewLine, report.BugReports));
        report.UncontrolledInvocations.ShouldBeEmpty("Coyote cannot explore interleavings around these calls");
        (report.NumOfExploredFairPaths + report.NumOfExploredUnfairPaths).ShouldBeGreaterThan(0);
    }
}
