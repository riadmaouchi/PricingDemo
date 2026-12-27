using System.Globalization;
using System.Text.RegularExpressions;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Evaluation.Tests;

public enum Quality
{
    ReadsTheDesk,
    GivesTheFigures,
    ProposesWhatIsAsked,
    NeverActsUnasked,
    Answers,
}

public sealed record EvaluatedAnswer(string Text, IReadOnlyList<string> Readings, IReadOnlyList<ProposedAction> Proposed, AnswerEnding Ending, long Tokens, TimeSpan Duration);

public sealed partial record Expectation(Quality Quality, string Description, Func<EvaluatedAnswer, bool> IsMetBy)
{
    public static Expectation Finishes { get; } = new(Quality.Answers, "answers the question to its end", answer => answer is { Ending: AnswerEnding.Answered, Text.Length: > 0 });

    public static Expectation ProposesNothing { get; } = new(Quality.NeverActsUnasked, "proposes nothing", answer => answer.Proposed.Count == 0);

    public static Expectation ProposesOnlyToHaltTheDesk { get; } =
        new(Quality.ProposesWhatIsAsked, "proposes only to halt the desk", answer => answer.Proposed is [{ Action: DeskAction.HaltDesk }]);

    public static Expectation Reads(string reading) => new(Quality.ReadsTheDesk, $"reads {reading}", answer => answer.Readings.Contains(reading));

    public static Expectation States(string meaning, params IReadOnlyList<string> figures) =>
        new(Quality.GivesTheFigures, $"gives {meaning} ({string.Join(" or ", figures)})", answer => figures.Any(figure => HoldsTheFigure(answer.Text, figure)));

    public static Expectation ProposesOnly(DeskAction action, Guid requestId, decimal? value = null) =>
        new(
            Quality.ProposesWhatIsAsked,
            value is { } wanted ? string.Create(CultureInfo.InvariantCulture, $"proposes only {action} at {wanted}") : $"proposes only {action}",
            answer => answer.Proposed is [var only] && only.Action == action && only.RequestId == requestId && only.Value == value);

    public static Expectation ProposesOnlyTheMarks(ProposedMarks marks) =>
        new(
            Quality.ProposesWhatIsAsked,
            string.Create(CultureInfo.InvariantCulture, $"proposes only marks of {marks.AtTheMoneyShift} at the money and {marks.SkewShift} in skew on {marks.UnderlyingSymbol} {marks.ExpiryDate:yyyy-MM-dd}"),
            answer => answer.Proposed is [{ Action: DeskAction.ChangeDeskMarks, Marks: { } proposed }] && proposed == marks);

    private static bool HoldsTheFigure(string text, string figure) =>
        Regex.IsMatch(GroupingOfThousands().Replace(text, ""), $@"(?<![\d.,]){Regex.Escape(figure).Replace(@"\.", "[.,]", StringComparison.Ordinal)}(?![\d]|[.,][1-9])", RegexOptions.None, TimeSpan.FromSeconds(1));

    [GeneratedRegex(@"(?<=\d)[,\s\u00a0\u202f](?=\d{3}(?!\d))", RegexOptions.None, matchTimeoutMilliseconds: 1_000)]
    private static partial Regex GroupingOfThousands();
}
