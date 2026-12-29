namespace TokenLedger.Entities;

public enum FreezeRefusal
{
    AlreadyFrozen,
    NotFrozen,
    SameTrader,
}

public sealed record AccountFreeze(string Reason, LedgerPerson FrozenBy, DateTimeOffset FrozenAt)
{
    public bool MayBeLiftedBy(LedgerPerson person) => person.IsAnotherThan(FrozenBy);
}

public sealed record FrozenAccount(string AccountId, AccountFreeze Freeze);
