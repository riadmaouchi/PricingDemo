using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public interface IAccountFreezes
{
    Task<FreezeRefusal?> FreezeAsync(FrozenAccount frozen, CancellationToken cancellationToken);

    Task<FreezeRefusal?> LiftAsync(string accountId, LedgerPerson liftedBy, DateTimeOffset liftedAt, string reason, CancellationToken cancellationToken);

    Task<IReadOnlyList<FrozenAccount>> ListAsync(CancellationToken cancellationToken);
}

public sealed class FreezeAccounts(IAccountFreezes freezes, TimeProvider timeProvider)
{
    public Task<FreezeRefusal?> FreezeAsync(string accountId, string reason, LedgerPerson frozenBy, CancellationToken cancellationToken) =>
        freezes.FreezeAsync(new FrozenAccount(accountId, new AccountFreeze(reason, frozenBy, timeProvider.GetUtcNow())), cancellationToken);

    public Task<FreezeRefusal?> LiftAsync(string accountId, string reason, LedgerPerson liftedBy, CancellationToken cancellationToken) =>
        freezes.LiftAsync(accountId, liftedBy, timeProvider.GetUtcNow(), reason, cancellationToken);

    public Task<IReadOnlyList<FrozenAccount>> ListAsync(CancellationToken cancellationToken) => freezes.ListAsync(cancellationToken);
}
