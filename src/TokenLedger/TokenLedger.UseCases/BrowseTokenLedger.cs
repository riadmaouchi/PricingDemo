using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed class BrowseTokenLedger(ITokenLedger ledger)
{
    public const int MostMovements = 200;

    public Task<TokenAccount?> FindAccountAsync(string accountId, CancellationToken cancellationToken) => ledger.FindAccountAsync(accountId, cancellationToken);

    public Task<IReadOnlyList<TokenMovement>> ListMovementsAsync(string accountId, int count, CancellationToken cancellationToken) =>
        ledger.ListMovementsAsync(accountId, Math.Clamp(count, 1, MostMovements), cancellationToken);

    public Task<ReserveAudit> AuditAsync(CancellationToken cancellationToken) => ledger.AuditAsync(cancellationToken);
}
