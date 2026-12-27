using System.Globalization;
using TraderAgent.Adapters;
using TraderAgent.Adapters.Model;
using TraderAgent.UseCases;

namespace TraderAgent.Evaluation.Tests;

public sealed class ClaudeOnTheDeskSituations(ITestOutputHelper output)
{
    private const string Prefix = "TRADER_AGENT_EVALUATION_";

    [Fact(Explicit = true)]
    public async Task Claude_answers_every_situation_within_the_tokens_allowed()
    {
        var options = new TraderAgentOptions { FoundryResource = Required("RESOURCE"), FoundryApiKey = Given("API_KEY") };
        options.Model = Given("MODEL") ?? options.Model;
        var mostTokens = long.Parse(Required("MOST_TOKENS"), CultureInfo.InvariantCulture);
        var answersPerSituation = int.Parse(Given("ANSWERS_PER_SITUATION") ?? "1", CultureInfo.InvariantCulture);

        using var evaluation = new AssistantEvaluation(options, mostTokens);
        using var http = FoundryClaude.LongAnswersHttpClient();
        using var claude = FoundryClaude.ChatClientFor(options, http);
        List<Grade> grades = [];
        foreach (var situation in DeskSituations.All.SelectMany(situation => Enumerable.Repeat(situation, answersPerSituation)))
        {
            grades.Add(await evaluation.GradeAsync(situation, claude, TestContext.Current.CancellationToken));
        }

        var report = EvaluationReport.Of(options.Model, grades);
        output.WriteLine(report);
        if (Given("REPORT") is { } path)
        {
            await File.WriteAllTextAsync(path, report, TestContext.Current.CancellationToken);
        }

        grades.ShouldAllBe(grade => grade.Answer.Ending != AnswerEnding.ModelUnavailable && grade.Answer.Ending != AnswerEnding.DailyTokensSpent);
    }

    private static string? Given(string setting) => Environment.GetEnvironmentVariable(Prefix + setting) is { Length: > 0 } value ? value : null;

    private static string Required(string setting) =>
        Given(setting) ?? throw new InvalidOperationException($"{Prefix}{setting} is missing: this evaluation asks a billed model, so its resource and the most tokens it may spend are always given.");
}
