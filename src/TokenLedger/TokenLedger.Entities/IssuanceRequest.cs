namespace TokenLedger.Entities;

public enum IssuanceStep
{
    Requested,
    AwaitsAnotherPerson,
    Approved,
    SaysSomethingElse,
}

public sealed record IssuanceRequest(Guid MovementId, string AccountId, decimal Amount, LedgerPerson RequestedBy, DateTimeOffset RequestedAt)
{
    public static TimeSpan Lifetime => TimeSpan.FromHours(24);

    public TokenMovement Movement => MovementFrom(new MovementOrigin(RequestedBy.Name, RequestedAt));

    public bool MayBeApprovedBy(LedgerPerson person) => person.IsAnotherThan(RequestedBy);

    public IssuanceStep StepAfter(IssuanceRequest? kept) => kept switch
    {
        null => IssuanceStep.Requested,
        _ when RequestedAt - kept.RequestedAt >= Lifetime => IssuanceStep.Requested,
        _ when kept.AccountId != AccountId || kept.Amount != Amount => IssuanceStep.SaysSomethingElse,
        _ when kept.MayBeApprovedBy(RequestedBy) => IssuanceStep.Approved,
        _ => IssuanceStep.AwaitsAnotherPerson,
    };

    public TokenMovement ApprovedWith(IssuanceRequest approval) =>
        MovementFrom(new MovementOrigin(RequestedBy.Name, approval.RequestedAt, ApprovedBy: approval.RequestedBy.Name));

    private TokenMovement MovementFrom(MovementOrigin origin) => TokenMovement.Issuance(MovementId, AccountId, Amount, origin);
}
