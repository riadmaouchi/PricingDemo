using System.Diagnostics.Metrics;
using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using TraderAgent.Adapters;
using TraderAgent.Adapters.Model;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Evaluation.Tests;

public sealed record Grade(Situation Situation, EvaluatedAnswer Answer)
{
    public IReadOnlyList<Expectation> Missed { get; } = [.. Situation.Expectations.Where(expectation => !expectation.IsMetBy(Answer))];
}

public sealed class AssistantEvaluation(TraderAgentOptions options, long mostTokens) : IDisposable
{
    private static readonly AssistedTrader Trader = new("evaluation", "Evaluation");

    private readonly ServiceProvider metering = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly SharedLedger ledger = new();

    public async Task<Grade> GradeAsync(Situation situation, IChatClient model, CancellationToken cancellationToken)
    {
        var time = new FakeTimeProvider(situation.Moment.Now);
        var controls = new RecordedControls(situation.Moment);
        var rules = options.ToActionRules() with
        {
            DeskCeiling = situation.Offered.ToDictionary(action => action, _ => new ActionSetting(ActionAutonomy.Propose)),
        };
        var policies = new TraderPolicies(controls, rules, time);
        var assistant = new ClaudeDeskAssistant(
            model,
            RecordedReading.AllOf(situation.Moment),
            new ProposeAction(controls, controls, controls, policies, rules, time),
            policies,
            options,
            new TraderAgentMetrics(metering.GetRequiredService<IMeterFactory>()),
            time,
            NullLogger<ClaudeDeskAssistant>.Instance);
        var limits = options.ToLimits() with { DailyTokens = new DailyTokenCeiling(mostTokens) };
        var turn = new AssistantTurn(Trader, TraderQuestion.From(situation.Question)!, null, new QuestionBudget(Trader.Id, default, limits, ledger));

        var text = new StringBuilder();
        List<string> readings = [];
        var ending = AnswerEnding.CutShort;
        var spentBefore = ledger.Spent;
        var startedAt = TestClock.Current.GetTimestamp();
        await foreach (var step in assistant.AnswerAsync(turn, cancellationToken))
        {
            switch (step)
            {
                case AnswerText written:
                    text.Append(written.Text);
                    break;
                case DeskRead read:
                    readings.Add(read.Reading);
                    break;
                case AssistantFinished finished:
                    ending = finished.Ending;
                    break;
            }
        }

        return new Grade(situation, new EvaluatedAnswer(text.ToString(), readings, controls.Proposed, ending, ledger.Spent - spentBefore, TestClock.Current.GetElapsedTime(startedAt)));
    }

    public void Dispose() => metering.Dispose();

    private sealed class SharedLedger : ITokenLedger
    {
        public long Spent { get; private set; }

        public Task<long> SpentAsync(string trader, DateOnly day) => Task.FromResult(Spent);

        public Task<long> SpendAsync(string trader, DateOnly day, long tokens) => Task.FromResult(Spent += tokens);
    }
}
