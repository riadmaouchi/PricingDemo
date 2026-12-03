using Microsoft.Coyote;
using Microsoft.Coyote.SystematicTesting;

namespace Concurrency.Tests;

public static class SystematicConcurrencyTesting
{
    public static void ExploreInterleavings(Func<Task> scenario, uint iterations = 300)
    {
        var configuration = Configuration.Create()
            .WithTestingIterations(iterations)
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
