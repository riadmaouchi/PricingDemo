namespace RequestHistory.Adapters.Persistence;

public sealed class DeskDecisionRecord
{
    public Guid DecisionId { get; set; }

    public DateTimeOffset DecidedAt { get; set; }

    public string DecidedBy { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string? UnderlyingSymbol { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    public string Before { get; set; } = string.Empty;

    public string After { get; set; } = string.Empty;

    public string? Reason { get; set; }
}
