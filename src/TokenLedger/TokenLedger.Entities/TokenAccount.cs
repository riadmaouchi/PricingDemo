namespace TokenLedger.Entities;

public sealed class TokenAccount(string accountId, decimal balance = 0m, decimal dollarsAwaitingIssuance = 0m, decimal pledged = 0m)
{
    public string AccountId { get; } = accountId;

    public decimal Balance { get; private set; } = balance;

    public decimal DollarsAwaitingIssuance { get; private set; } = dollarsAwaitingIssuance;

    public decimal Pledged { get; private set; } = pledged;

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
