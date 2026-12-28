using RequestHistory.Contracts;

namespace Quoting.Grains;

[GenerateSerializer]
[Alias("Quoting.UntoldDeskDecision")]
public sealed record UntoldDeskDecision(
    [property: Id(0)] Guid DecisionId,
    [property: Id(1)] DateTimeOffset DecidedAt,
    [property: Id(2)] string DecidedBy,
    [property: Id(3)] string Kind,
    [property: Id(4)] string Before,
    [property: Id(5)] string After,
    [property: Id(6)] string Reason)
{
    private const string Quoting = "quoting";
    private const string Halted = "halted";

    public static UntoldDeskDecision OfHalt(DateTimeOffset haltedAt, string haltedBy, string reason) =>
        new(Guid.CreateVersion7(), haltedAt, haltedBy, "DeskHalted", Quoting, Halted, reason);

    public static UntoldDeskDecision OfResumption(DateTimeOffset resumedAt, string resumedBy, string haltReason) =>
        new(Guid.CreateVersion7(), resumedAt, resumedBy, "DeskResumed", Halted, Quoting, haltReason);

    public DeskDecisionTaken ToDecision() => new(DecisionId, DecidedAt, DecidedBy, Kind, null, null, Before, After, Reason);
}
