using System.Globalization;

namespace RequestHistory.Entities;

public sealed record DeskDecision(
    Guid DecisionId,
    DateTimeOffset DecidedAt,
    string DecidedBy,
    string Kind,
    string? UnderlyingSymbol,
    DateOnly? ExpiryDate,
    string Before,
    string After,
    string? Reason)
{
    public const string Header = "decision_id,decided_at,decided_by,kind,underlying,expiry,before,after,reason";

    public string Line => string.Join(',', new[]
    {
        DecisionId.ToString(),
        DecidedAt.ToString("O", CultureInfo.InvariantCulture),
        DecidedBy,
        Kind,
        UnderlyingSymbol ?? string.Empty,
        ExpiryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
        Before,
        After,
        Reason ?? string.Empty,
    }.Select(DecisionAudit.CellOf));
}
