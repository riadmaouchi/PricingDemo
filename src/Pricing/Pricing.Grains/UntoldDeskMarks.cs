using System.Globalization;
using Pricing.Contracts;
using RequestHistory.Contracts;

namespace Pricing.Grains;

[GenerateSerializer]
[Alias("Pricing.UntoldDeskMarks")]
public sealed record UntoldDeskMarks(
    [property: Id(0)] Guid DecisionId,
    [property: Id(1)] DateOnly ExpiryDate,
    [property: Id(2)] double PreviousAtTheMoneyShift,
    [property: Id(3)] double PreviousSkewShift,
    [property: Id(4)] DeskVolatilityMarksRevision Revision)
{
    public const string MarksChanged = "DeskMarksChanged";

    public DeskDecisionTaken ToDecision(string underlyingSymbol) =>
        new(
            DecisionId,
            Revision.ChangedAt,
            Revision.ChangedBy,
            MarksChanged,
            underlyingSymbol,
            ExpiryDate,
            TermsOf(PreviousAtTheMoneyShift, PreviousSkewShift),
            TermsOf(Revision.AtTheMoneyShift, Revision.SkewShift),
            Revision.Reason);

    private static string TermsOf(double atTheMoneyShift, double skewShift) =>
        string.Create(CultureInfo.InvariantCulture, $"at the money {atTheMoneyShift}; skew {skewShift}");
}
