using RequestHistory.Contracts;

namespace Quoting.Grains;

[GenerateSerializer]
[Alias("Quoting.UntoldHalt")]
public sealed record UntoldHalt(
    [property: Id(0)] Guid DecisionId,
    [property: Id(1)] DateTimeOffset DecidedAt,
    [property: Id(2)] string DecidedBy,
    [property: Id(3)] bool IsHalted,
    [property: Id(4)] string Reason)
{
    public const string DeskHalted = "DeskHalted";
    public const string DeskResumed = "DeskResumed";
    private const string Quoting = "quoting";
    private const string Halted = "halted";

    public DeskDecisionTaken ToDecision() =>
        new(DecisionId, DecidedAt, DecidedBy, IsHalted ? DeskHalted : DeskResumed, null, null, IsHalted ? Quoting : Halted, IsHalted ? Halted : Quoting, Reason);
}
