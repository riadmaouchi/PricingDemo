using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed record MovementOutcome(TokenMovement? Recorded, MovementRefusal? Refusal, bool WasAlreadyRecorded = false, bool AwaitsApproval = false)
{
    public static MovementOutcome AwaitingApproval => new(null, null, AwaitsApproval: true);

    public bool ChangesTheLedger => Recorded is not null && !WasAlreadyRecorded;

    public static MovementOutcome Of(TokenMovement recorded) => new(recorded, null);

    public static MovementOutcome Refused(MovementRefusal refusal) => new(null, refusal);

    public static MovementOutcome Repeated(TokenMovement asked, TokenMovement recorded) =>
        recorded.SaysTheSameAs(asked) ? new(recorded, null, WasAlreadyRecorded: true) : Refused(MovementRefusal.MovementIdAlreadyUsed);
}

public interface ITokenLedger
{
    Task<MovementOutcome> RecordAsync(TokenMovement movement, CancellationToken cancellationToken, decimal? pledgeToKeep = null);

    Task<MovementOutcome> IssueWithTwoPeopleAsync(IssuanceRequest asked, CancellationToken cancellationToken);

    Task<TokenAccount?> FindAccountAsync(string accountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TokenMovement>> ListMovementsAsync(string accountId, int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<IssuanceRequest>> ListIssuanceRequestsAsync(DateTimeOffset requestedAfter, CancellationToken cancellationToken);

    Task<ReserveAudit> AuditAsync(CancellationToken cancellationToken);
}
