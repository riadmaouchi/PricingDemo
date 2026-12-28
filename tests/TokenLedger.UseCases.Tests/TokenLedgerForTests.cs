using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

internal sealed class TokenLedgerForTests : ITokenLedger
{
    public static readonly ReserveAudit Audit = new(10m, 4m, 4m, 6m, 10m, 4m);

    public List<TokenMovement> Asked { get; } = [];

    public List<int> CountsRead { get; } = [];

    public Task<MovementOutcome> RecordAsync(TokenMovement movement, CancellationToken cancellationToken)
    {
        Asked.Add(movement);
        return Task.FromResult(MovementOutcome.Of(movement));
    }

    public Task<TokenAccount?> FindAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Task.FromResult(accountId == "desk" ? new TokenAccount("desk", 4m, 6m) : null);

    public Task<IReadOnlyList<TokenMovement>> ListMovementsAsync(string accountId, int count, CancellationToken cancellationToken)
    {
        CountsRead.Add(count);
        return Task.FromResult<IReadOnlyList<TokenMovement>>([.. Asked.Where(movement => movement.Accounts.Contains(accountId))]);
    }

    public Task<ReserveAudit> AuditAsync(CancellationToken cancellationToken) => Task.FromResult(Audit);
}
