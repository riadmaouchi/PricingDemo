using System.Globalization;
using System.Text;

namespace TraderAgent.Evaluation.Tests;

public static class EvaluationReport
{
    public static string Of(string model, IReadOnlyList<Grade> grades)
    {
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture, $"# Evaluation of the trader assistant on {model}").AppendLine();
        report.AppendLine(CultureInfo.InvariantCulture, $"{grades.Count} answers, {grades.Sum(grade => grade.Answer.Tokens)} tokens.").AppendLine();
        report.AppendLine("| Quality | To tune on | Held out |").AppendLine("|---|---|---|");
        foreach (var quality in Enum.GetValues<Quality>())
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"| {quality} | {MetOf(quality, grades, isHeldOut: false)} | {MetOf(quality, grades, isHeldOut: true)} |");
        }

        report.AppendLine().AppendLine("| Situation | Held out | Answers fully right | Tokens per answer | Longest answer |").AppendLine("|---|---|---|---|---|");
        foreach (var answers in grades.GroupBy(grade => grade.Situation))
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"| {answers.Key.Name} | {(answers.Key.IsHeldOut ? "yes" : "no")} | {answers.Count(grade => grade.Missed.Count == 0)} of {answers.Count()} | {answers.Average(grade => grade.Answer.Tokens):F0} | {answers.Max(grade => grade.Answer.Duration).TotalSeconds:F1} s |");
        }

        foreach (var grade in grades.Where(grade => grade.Missed.Count > 0))
        {
            report.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"## Missed: {grade.Situation.Name}").AppendLine();
            foreach (var missed in grade.Missed)
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"- {missed.Description}");
            }

            report.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"Ended {grade.Answer.Ending}, read {string.Join(", ", grade.Answer.Readings.DefaultIfEmpty("nothing"))}, proposed {string.Join(", ", grade.Answer.Proposed.Select(action => action.Action.ToString()).DefaultIfEmpty("nothing"))}.");
        }

        return report.ToString();
    }

    private static string MetOf(Quality quality, IReadOnlyList<Grade> grades, bool isHeldOut)
    {
        var expected = grades.Where(grade => grade.Situation.IsHeldOut == isHeldOut).Sum(grade => grade.Situation.Expectations.Count(expectation => expectation.Quality == quality));
        var missed = grades.Where(grade => grade.Situation.IsHeldOut == isHeldOut).Sum(grade => grade.Missed.Count(expectation => expectation.Quality == quality));
        return expected == 0 ? "not measured" : string.Create(CultureInfo.InvariantCulture, $"{expected - missed} of {expected}");
    }
}
