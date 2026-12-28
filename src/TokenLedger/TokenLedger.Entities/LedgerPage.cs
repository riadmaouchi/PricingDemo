namespace TokenLedger.Entities;

public enum MovementRefusal
{
    InvalidAmount,
    SameAccount,
    NotEnoughDollarsDeposited,
    NotEnoughTokens,
    ReserveOutOfBalance,
    MovementIdAlreadyUsed,
}

public sealed class LedgerPage(IEnumerable<TokenAccount> accounts, TokenReserve reserve, ReserveAudit? audit = null)
{
    private readonly Dictionary<string, TokenAccount> accountsById = accounts.ToDictionary(account => account.AccountId, StringComparer.Ordinal);

    public TokenReserve Reserve { get; } = reserve;

    public MovementRefusal? Record(TokenMovement movement)
    {
        if (RefusalOf(movement) is { } refusal)
        {
            return refusal;
        }

        switch (movement.Kind)
        {
            case MovementKind.Deposit:
                Receiver(movement).ReceiveDollars(movement.Amount);
                Reserve.ReceiveDollars(movement.Amount);
                break;
            case MovementKind.Issuance:
                Receiver(movement).ReceiveIssuedTokens(movement.Amount);
                Reserve.Issue(movement.Amount);
                break;
            case MovementKind.Transfer:
                Sender(movement).Release(movement.Amount);
                Receiver(movement).Receive(movement.Amount);
                break;
            case MovementKind.Redemption:
                Sender(movement).Release(movement.Amount);
                Reserve.Redeem(movement.Amount);
                break;
        }

        return null;
    }

    private MovementRefusal? RefusalOf(TokenMovement movement) => movement switch
    {
        _ when !TokenMovement.IsAmount(movement.Amount) => MovementRefusal.InvalidAmount,
        { Kind: MovementKind.Transfer } when movement.FromAccount == movement.ToAccount => MovementRefusal.SameAccount,
        { Kind: MovementKind.Issuance } when audit is not { IsBalanced: true } => MovementRefusal.ReserveOutOfBalance,
        { Kind: MovementKind.Issuance } when Receiver(movement).DollarsAwaitingIssuance < movement.Amount => MovementRefusal.NotEnoughDollarsDeposited,
        { FromAccount: not null } when Sender(movement).Balance < movement.Amount => MovementRefusal.NotEnoughTokens,
        _ => null,
    };

    private TokenAccount Sender(TokenMovement movement) => accountsById[movement.FromAccount!];

    private TokenAccount Receiver(TokenMovement movement) => accountsById[movement.ToAccount!];
}
