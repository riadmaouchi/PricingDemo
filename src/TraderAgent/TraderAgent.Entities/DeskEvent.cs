namespace TraderAgent.Entities;

public enum DeskEventKind
{
    ExposureNearItsLimit,
    VenueWentSilent,
    RequestOpened,
    DeskMarksAboutToEnd,
}

public sealed record DeskEvent(DeskEventKind Kind, string Subject, string Told)
{
    public string Key => $"{Kind}:{Subject}";
}

public sealed record DeskSight(IReadOnlyList<DeskEvent> Holding)
{
    public IReadOnlyList<DeskEvent> NewSince(DeskSight before) =>
        [.. Holding.ExceptBy(before.Holding.Select(held => held.Key), held => held.Key).OrderBy(held => held.Kind)];
}
