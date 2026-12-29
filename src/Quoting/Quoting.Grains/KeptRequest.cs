using Quoting.Entities;

namespace Quoting.Grains;

public sealed record KeptRequest(
    QuoteStreamSnapshot Request,
    IReadOnlyList<Guid> UnpublishedLegs,
    DateTimeOffset? SettledAt,
    bool HistoryArchived,
    IReadOnlyList<MarkOutPoint> MarkOuts);
