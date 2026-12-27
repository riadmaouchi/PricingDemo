namespace TraderAgent.Entities;

public enum DeskEventKind
{
    ExposureNearItsLimit,
    VenueWentSilent,
    RequestOpened,
    DeskMarksAboutToEnd,
    VenuesCrossed,
    EdgeBeyondTheThreshold,
}

public sealed record DeskEvent(DeskEventKind Kind, string Subject, string Told)
{
    public bool IsOfAChain => Kind is DeskEventKind.VenuesCrossed or DeskEventKind.EdgeBeyondTheThreshold;

    public string Key => $"{Kind}:{Subject}";
}

public sealed record DeskSight(IReadOnlyList<DeskEvent> Holding, IReadOnlyList<string>? Chains = null)
{
    public IReadOnlyList<DeskEvent> NewSince(DeskSight before) =>
        [
            .. Holding
                .ExceptBy(before.Holding.Select(held => held.Key), held => held.Key)
                .Where(held => !held.IsOfAChain || before.Chains?.Contains(held.Subject) == true)
                .OrderBy(held => held.Kind),
        ];
}
