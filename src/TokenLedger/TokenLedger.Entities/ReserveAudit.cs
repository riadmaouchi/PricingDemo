namespace TokenLedger.Entities;

public sealed record ReserveAudit(
    decimal ReserveDollars,
    decimal TokensInCirculation,
    decimal TokensHeldByAccounts,
    decimal DollarsAwaitingIssuance,
    decimal DollarsOfTheMovements,
    decimal TokensOfTheMovements)
{
    public decimal TokensGap => TokensHeldByAccounts - TokensInCirculation;

    public decimal ReserveGap => ReserveDollars - TokensInCirculation - DollarsAwaitingIssuance;

    public bool IsBalanced =>
        TokensGap == 0m
        && ReserveGap == 0m
        && DollarsOfTheMovements == ReserveDollars
        && TokensOfTheMovements == TokensInCirculation;
}
