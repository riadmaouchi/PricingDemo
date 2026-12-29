namespace TokenLedger.Entities;

public sealed class TokenAccount(string accountId, decimal balance = 0m, decimal dollarsAwaitingIssuance = 0m, decimal pledged = 0m, AccountFreeze? freeze = null)
{
    public string AccountId { get; } = accountId;

    public decimal Balance { get; private set; } = balance;

    public decimal DollarsAwaitingIssuance { get; private set; } = dollarsAwaitingIssuance;

    public decimal Pledged { get; private set; } = pledged;

    public AccountFreeze? Freeze { get; private set; } = freeze;

    public FreezeRefusal? FreezeWith(AccountFreeze freeze)
    {
        if (Freeze is not null)
        {
            return FreezeRefusal.AlreadyFrozen;
        }

        Freeze = freeze;
        return null;
    }

    public FreezeRefusal? LiftFreeze(LedgerPerson liftedBy)
    {
        if (Freeze is null)
        {
            return FreezeRefusal.NotFrozen;
        }

        if (!Freeze.MayBeLiftedBy(liftedBy))
        {
            return FreezeRefusal.SameTrader;
        }

        Freeze = null;
        return null;
    }

    internal void ReceiveDollars(decimal dollars) => DollarsAwaitingIssuance += dollars;

    internal void ReceiveIssuedTokens(decimal amount)
    {
        DollarsAwaitingIssuance -= amount;
        Balance += amount;
    }

    internal void Receive(decimal amount) => Balance += amount;

    internal void Release(decimal amount) => Balance -= amount;

    internal void Pledge(decimal amount)
    {
        Balance -= amount;
        Pledged += amount;
    }

    internal void TakeBackPledge(decimal amount)
    {
        Pledged -= amount;
        Balance += amount;
    }
}
