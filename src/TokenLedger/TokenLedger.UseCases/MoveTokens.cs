using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed class MoveTokens(ITokenLedger ledger, TimeProvider timeProvider)
{
    public Task<MovementOutcome> DepositAsync(Guid movementId, string account, decimal dollars, string requestedBy, CancellationToken cancellationToken) =>
        RecordAsync(TokenMovement.Deposit(movementId, account, dollars, OriginOf(requestedBy)), cancellationToken);

    public Task<MovementOutcome> IssueAsync(Guid movementId, string account, decimal amount, string requestedBy, CancellationToken cancellationToken) =>
        RecordAsync(TokenMovement.Issuance(movementId, account, amount, OriginOf(requestedBy)), cancellationToken);

    public Task<MovementOutcome> TransferAsync(Guid movementId, string fromAccount, string toAccount, decimal amount, string requestedBy, string? reference, CancellationToken cancellationToken) =>
        RecordAsync(TokenMovement.Transfer(movementId, fromAccount, toAccount, amount, OriginOf(requestedBy, reference)), cancellationToken);

    public Task<MovementOutcome> RedeemAsync(Guid movementId, string account, decimal amount, string requestedBy, CancellationToken cancellationToken) =>
        RecordAsync(TokenMovement.Redemption(movementId, account, amount, OriginOf(requestedBy)), cancellationToken);

    private Task<MovementOutcome> RecordAsync(TokenMovement movement, CancellationToken cancellationToken) =>
        TokenMovement.IsAmount(movement.Amount)
            ? ledger.RecordAsync(movement, cancellationToken)
            : Task.FromResult(MovementOutcome.Refused(MovementRefusal.InvalidAmount));

    private MovementOrigin OriginOf(string requestedBy, string? reference = null) => new(requestedBy, timeProvider.GetUtcNow(), reference);
}
