using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed class MoveTokens(ITokenLedger ledger, MeasureMargins margins, TimeProvider timeProvider)
{
    public Task<MovementOutcome> DepositAsync(Guid movementId, string account, decimal dollars, string requestedBy, CancellationToken cancellationToken) =>
        RecordAsync(TokenMovement.Deposit(movementId, account, dollars, OriginOf(requestedBy)), cancellationToken);

    public Task<MovementOutcome> IssueAsync(Guid movementId, string account, decimal amount, LedgerPerson requestedBy, CancellationToken cancellationToken) =>
        TokenMovement.IsAmount(amount)
            ? ledger.IssueWithTwoPeopleAsync(new IssuanceRequest(movementId, account, amount, requestedBy, timeProvider.GetUtcNow()), cancellationToken)
            : Task.FromResult(MovementOutcome.Refused(MovementRefusal.InvalidAmount));

    public Task<MovementOutcome> TransferAsync(Guid movementId, string fromAccount, string toAccount, decimal amount, string requestedBy, string? reference, CancellationToken cancellationToken) =>
        RecordAsync(TokenMovement.Transfer(movementId, fromAccount, toAccount, amount, OriginOf(requestedBy, reference)), cancellationToken);

    public Task<MovementOutcome> RedeemAsync(Guid movementId, string account, decimal amount, string requestedBy, CancellationToken cancellationToken) =>
        RecordAsync(TokenMovement.Redemption(movementId, account, amount, OriginOf(requestedBy)), cancellationToken);

    public Task<MovementOutcome> PledgeAsync(Guid movementId, string account, decimal amount, string requestedBy, CancellationToken cancellationToken) =>
        RecordAsync(TokenMovement.Pledge(movementId, account, amount, OriginOf(requestedBy)), cancellationToken);

    public async Task<MovementOutcome> ReleasePledgeAsync(Guid movementId, string account, decimal amount, string requestedBy, CancellationToken cancellationToken) =>
        await RecordAsync(
            TokenMovement.PledgeRelease(movementId, account, amount, OriginOf(requestedBy)),
            cancellationToken,
            (await margins.MeasureAsync(account, cancellationToken)).PledgeToKeep);

    private Task<MovementOutcome> RecordAsync(TokenMovement movement, CancellationToken cancellationToken, decimal? pledgeToKeep = null) =>
        TokenMovement.IsAmount(movement.Amount)
            ? ledger.RecordAsync(movement, cancellationToken, pledgeToKeep)
            : Task.FromResult(MovementOutcome.Refused(MovementRefusal.InvalidAmount));

    private MovementOrigin OriginOf(string requestedBy, string? reference = null) => new(requestedBy, timeProvider.GetUtcNow(), reference);
}
