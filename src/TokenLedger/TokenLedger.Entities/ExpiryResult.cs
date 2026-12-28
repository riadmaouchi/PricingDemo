namespace TokenLedger.Entities;

public sealed record ExpiryResult(string Client, DeliveredOption Option, decimal Quantity, decimal Amount)
{
    public string Payer => Quantity > 0m ? TradeSettlement.DeskAccount : Client;

    public string Receiver => Quantity > 0m ? Client : TradeSettlement.DeskAccount;

    public bool IsWorthless => Amount == 0m;

    public static ExpiryResult Of(OptionHolding holding, decimal deliveryPrice, decimal unitsPerContract) =>
        new(
            holding.AccountId,
            holding.Option,
            holding.Quantity,
            decimal.Round(Math.Abs(holding.Quantity) * holding.Option.IntrinsicValueAt(deliveryPrice) * unitsPerContract, TokenMovement.Decimals));

    public TokenMovement? PledgeUsedAt(TokenAccount payer, DateTimeOffset now)
    {
        var missing = Amount - payer.Balance;
        return missing > 0m && payer.Pledged >= missing
            ? TokenMovement.PledgeRelease(Guid.CreateVersion7(now), Payer, missing, new MovementOrigin(TradeSettlement.RequestedBy, now, $"result {Option.OptionId}"))
            : null;
    }

    public TokenMovement PaymentAt(DateTimeOffset now) =>
        TokenMovement.Transfer(Guid.CreateVersion7(now), Payer, Receiver, Amount, new MovementOrigin(TradeSettlement.RequestedBy, now, $"result {Option.OptionId}"));
}
