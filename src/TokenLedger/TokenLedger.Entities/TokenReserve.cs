namespace TokenLedger.Entities;

public sealed class TokenReserve(decimal dollars = 0m, decimal tokensInCirculation = 0m)
{
    public decimal Dollars { get; private set; } = dollars;

    public decimal TokensInCirculation { get; private set; } = tokensInCirculation;

    internal void ReceiveDollars(decimal dollars) => Dollars += dollars;

    internal void Issue(decimal amount) => TokensInCirculation += amount;

    internal void Redeem(decimal amount)
    {
        TokensInCirculation -= amount;
        Dollars -= amount;
    }
}
