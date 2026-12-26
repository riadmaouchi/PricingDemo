using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Quoting.Adapters;
using Quoting.Adapters.Studies;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class QuotingRulesStudyServiceTests
{
    [Fact]
    public async Task A_round_the_store_refuses_is_followed_by_another_one()
    {
        var clock = new FakeTimeProvider();
        var secondRound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var studies = Substitute.For<IQuotingRulesStudies>();
        var rounds = 0;
        studies.UnfinishedAsync().Returns(_ =>
        {
            if (Interlocked.Increment(ref rounds) == 1)
            {
                throw new TimeoutException("The store does not answer.");
            }

            secondRound.TrySetResult();
            return [];
        });
        await using var services = new ServiceCollection()
            .AddSingleton(studies)
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(new CompareQuotingRules(Substitute.For<IRecordedRequests>(), Substitute.For<IRecordedValuations>(), new LiveQuotingOptions().ToLiveQuoting()))
            .AddTransient<StudyQuotingRules>()
            .BuildServiceProvider();
        using var service = new QuotingRulesStudyService(services.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<QuotingRulesStudyService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);
        while (!secondRound.Task.IsCompleted)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            clock.Advance(QuotingRulesStudyService.RoundInterval);
            await Task.Yield();
        }

        await service.StopAsync(TestContext.Current.CancellationToken);
        service.ExecuteTask.ShouldNotBeNull().IsFaulted.ShouldBeFalse();
    }
}
