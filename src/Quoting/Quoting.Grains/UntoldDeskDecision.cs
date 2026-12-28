using System.Globalization;
using Quoting.Entities;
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

    public static UntoldDeskDecision OfRaiseAsked(LimitRaise raise) =>
        new(Guid.CreateVersion7(), raise.AskedAt, raise.AskedBy.Name, "LimitRaiseAsked", LimitAt(raise, raise.UsualLimit), $"{LimitAt(raise, raise.RaisedTo)} asked", raise.Reason);

    public static UntoldDeskDecision OfRaiseApproved(LimitRaise raise, DateTimeOffset approvedAt, string approvedBy) =>
        new(
            Guid.CreateVersion7(),
            approvedAt,
            approvedBy,
            "LimitRaiseApproved",
            LimitAt(raise, raise.UsualLimit),
            string.Create(CultureInfo.InvariantCulture, $"{LimitAt(raise, raise.RaisedTo)} until {raise.EndsAt:yyyy-MM-dd HH:mm} UTC, asked by {raise.AskedBy.Name}"),
            raise.Reason);

    public static UntoldDeskDecision OfRaiseEnded(LimitRaise raise, DateTimeOffset endedAt, string endedBy) =>
        new(
            Guid.CreateVersion7(),
            endedAt,
            endedBy,
            raise.IsApproved ? "LimitRaiseEnded" : "LimitRaiseDeclined",
            raise.IsApproved ? LimitAt(raise, raise.RaisedTo) : $"{LimitAt(raise, raise.RaisedTo)} asked",
            LimitAt(raise, raise.UsualLimit),
            raise.Reason);

    private static string LimitAt(LimitRaise raise, decimal amount) => string.Create(CultureInfo.InvariantCulture, $"{raise.Limit} {amount:0.########}");

    public DeskDecisionTaken ToDecision() => new(DecisionId, DecidedAt, DecidedBy, Kind, null, null, Before, After, Reason);
}
