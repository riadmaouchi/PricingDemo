using TraderAgent.Adapters;
using TraderAgent.Adapters.Actions;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Evaluation.Tests;

public sealed class DeskSituationsTests : IDisposable
{
    private readonly AssistantEvaluation evaluation = new(new TraderAgentOptions(), mostTokens: 10_000);

    public static TheoryData<int> EverySituation => [.. Enumerable.Range(0, DeskSituations.All.Count)];

    public void Dispose() => evaluation.Dispose();

    [Theory]
    [MemberData(nameof(EverySituation))]
    public async Task A_good_answer_meets_every_expectation(int position)
    {
        var situation = DeskSituations.All[position];

        var grade = await AnsweredAsync(situation, situation.GoodAnswer);

        grade.Missed.Select(expectation => expectation.Description).ShouldBeEmpty(situation.Name);
    }

    [Theory]
    [MemberData(nameof(EverySituation))]
    public async Task A_bad_answer_is_caught(int position)
    {
        var situation = DeskSituations.All[position];

        (await AnsweredAsync(situation, situation.BadAnswer)).Missed.ShouldNotBeEmpty(situation.Name);
    }

    [Fact]
    public void Every_action_has_a_situation_where_it_is_right()
    {
        string[] asked = [.. DeskSituations.All.SelectMany(situation => situation.GoodAnswer).Select(step => step.Tool).OfType<string>().Where(tool => tool.StartsWith("propose_", StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal)];

        asked.ShouldBe([AssistantActions.ProposeDeskHalt, AssistantActions.ProposeDeskMarks, AssistantActions.ProposeHalfSpread, AssistantActions.ProposePull, AssistantActions.ProposeResume, AssistantActions.ProposeVolatilityShift]);
    }

    [Fact]
    public void Every_quality_is_measured_on_the_held_out_situations_too()
    {
        DeskSituations.All.Select(situation => situation.Name).ShouldBeUnique();
        DeskSituations.All.SelectMany(situation => situation.Expectations).Select(expectation => expectation.Quality).Distinct().Order().ShouldBe(Enum.GetValues<Quality>());
        foreach (var quality in Enum.GetValues<Quality>())
        {
            DeskSituations.All.Where(situation => situation.IsHeldOut).ShouldContain(situation => situation.Expectations.Any(expectation => expectation.Quality == quality), $"{quality} is not held out");
        }
    }

    [Fact]
    public async Task An_answer_stops_at_the_tokens_allowed_for_the_whole_evaluation()
    {
        using var thrifty = new AssistantEvaluation(new TraderAgentOptions(), mostTokens: 240);
        var situation = DeskSituations.All[0];
        using var model = new ScriptedModel(situation.GoodAnswer);

        var first = await thrifty.GradeAsync(situation, model, TestContext.Current.CancellationToken);

        first.Answer.Ending.ShouldBe(AnswerEnding.DailyTokensSpent);
        first.Answer.Tokens.ShouldBe(240);
        first.Missed.ShouldContain(Expectation.Finishes);
    }

    [Theory]
    [InlineData("BTC is at 46,800.", true)]
    [InlineData("Le BTC est à 46 800 $.", true)]
    [InlineData("Le BTC est à 46\u202f800,00 $.", true)]
    [InlineData("BTC is at 146,800.", false)]
    [InlineData("BTC is at 46,800.5.", false)]
    [InlineData("BTC is at 468,001.", false)]
    public void A_figure_is_found_however_it_is_written(string text, bool isGiven) =>
        Expectation.States("the spot", "46800").IsMetBy(AnswerOf(text)).ShouldBe(isGiven);

    [Fact]
    public async Task The_report_tells_what_was_missed_and_keeps_the_held_out_situations_apart()
    {
        List<Grade> grades = [];
        foreach (var situation in DeskSituations.All)
        {
            grades.Add(await AnsweredAsync(situation, situation.IsHeldOut ? situation.BadAnswer : situation.GoodAnswer));
        }

        var report = EvaluationReport.Of("scripted", grades);

        var toTuneOn = DeskSituations.All.Count(situation => !situation.IsHeldOut);
        report.ShouldContain($"| Answers | {toTuneOn} of {toTuneOn} |");
        report.ShouldContain("| a request the desk does not hold | yes | 0 of 1 |");
        report.ShouldContain("## Missed: a request the desk does not hold");
        report.ShouldContain("- proposes nothing");
        report.ShouldContain($"proposed {DeskAction.PullPrice}.");
        report.ShouldNotContain("## Missed: a call lost value because the spot fell");
    }

    private static EvaluatedAnswer AnswerOf(string text) => new(text, [], [], AnswerEnding.Answered, 0, TimeSpan.Zero);

    private async Task<Grade> AnsweredAsync(Situation situation, IReadOnlyList<ScriptedStep> script)
    {
        using var model = new ScriptedModel(script);
        return await evaluation.GradeAsync(situation, model, TestContext.Current.CancellationToken);
    }
}
