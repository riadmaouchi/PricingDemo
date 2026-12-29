using TokenLedger.Entities;

namespace TokenLedger.Api;

public sealed record AccountMovementRequest(string? Account, decimal Amount);

public sealed record TransferRequest(string? FromAccount, string? ToAccount, decimal Amount, string? Reference = null);

public sealed record AccountFreezeResponse(string AccountId, string Reason, string FrozenBy, DateTimeOffset FrozenAt, bool YouMayLift)
{
    public static AccountFreezeResponse Of(FrozenAccount frozen, LedgerPerson reader) =>
        new(frozen.AccountId, frozen.Freeze.Reason, frozen.Freeze.FrozenBy.Name, frozen.Freeze.FrozenAt, frozen.Freeze.MayBeLiftedBy(reader));
}

public sealed record TokenAccountResponse(string AccountId, decimal Balance, decimal DollarsAwaitingIssuance, decimal Pledged, AccountFreezeResponse? Freeze = null)
{
    public static TokenAccountResponse Of(TokenAccount account, LedgerPerson reader) => new(
        account.AccountId,
        account.Balance,
        account.DollarsAwaitingIssuance,
        account.Pledged,
        account.Freeze is { } freeze ? AccountFreezeResponse.Of(new FrozenAccount(account.AccountId, freeze), reader) : null);
}

public sealed record IssuanceAwaitingApprovalResponse(Guid MovementId, string Account, decimal Amount);

public sealed record IssuanceRequestResponse(Guid MovementId, string Account, decimal Amount, string RequestedBy, DateTimeOffset RequestedAt, bool YouMayApprove)
{
    public static IssuanceRequestResponse Of(IssuanceRequest request, LedgerPerson reader) =>
        new(request.MovementId, request.AccountId, request.Amount, request.RequestedBy.Name, request.RequestedAt, request.MayBeApprovedBy(reader));
}

public sealed record TokenMovementResponse(
    Guid MovementId,
    string Kind,
    string? FromAccount,
    string? ToAccount,
    decimal Amount,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    string? Reference,
    string? ApprovedBy = null)
{
    public static TokenMovementResponse Of(TokenMovement movement) =>
        new(
            movement.MovementId,
            movement.Kind.ToString(),
            movement.FromAccount,
            movement.ToAccount,
            movement.Amount,
            movement.Origin.RequestedBy,
            movement.Origin.RequestedAt,
            movement.Origin.Reference,
            movement.Origin.ApprovedBy);
}

public sealed record ReserveAuditResponse(
    bool IsBalanced,
    decimal ReserveDollars,
    decimal TokensInCirculation,
    decimal TokensHeldByAccounts,
    decimal DollarsAwaitingIssuance,
    decimal TokensGap,
    decimal ReserveGap)
{
    public static ReserveAuditResponse Of(ReserveAudit audit) =>
        new(audit.IsBalanced, audit.ReserveDollars, audit.TokensInCirculation, audit.TokensHeldByAccounts, audit.DollarsAwaitingIssuance, audit.TokensGap, audit.ReserveGap);
}
