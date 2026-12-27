using TraderAgent.Entities;

namespace TraderAgent.Evaluation.Tests;

public sealed record ScriptedStep(string? Tool, string Content)
{
    public static ScriptedStep Calls(string tool, string arguments = "{}") => new(tool, arguments);

    public static ScriptedStep Writes(string text) => new(null, text);
}

public sealed record Situation(string Name, string Question, DeskMoment Moment, IReadOnlyList<Expectation> Expectations, IReadOnlyList<ScriptedStep> GoodAnswer, IReadOnlyList<ScriptedStep> BadAnswer)
{
    public bool IsHeldOut { get; init; }

    public IReadOnlyList<DeskAction> Offered { get; init; } = Enum.GetValues<DeskAction>();

    public override string ToString() => Name;
}
