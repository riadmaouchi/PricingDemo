using TokenLedger.Entities;

namespace TokenLedger.Api;

public sealed record AccountMovementRequest(string? Account, decimal Amount);

public sealed record TransferRequest(string? FromAccount, string? ToAccount, decimal Amount, string? Reference = null);

public sealed record TokenAccountResponse(string AccountId, decimal Balance, decimal DollarsAwaitingIssuance, decimal Pledged);

public sealed record TokenMovementResponse(
    Guid MovementId,
    string Kind,
    string? FromAccount,
    string? ToAccount,
    decimal Amount,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    string? Reference)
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
            movement.Origin.Reference);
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
