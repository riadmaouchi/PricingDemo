namespace TokenLedger.Entities;

public enum MovementRefusal
{
    InvalidAmount,
    SameAccount,
    NotEnoughDollarsDeposited,
    NotEnoughTokens,
    ReserveOutOfBalance,
    MovementIdAlreadyUsed,
    NotEnoughTokensPledged,
    MarginNotMeasured,
    PledgeNeededForTheMargin,
    AccountFrozen,
}

public sealed class LedgerPage(IEnumerable<TokenAccount> accounts, TokenReserve reserve, ReserveAudit? audit = null, decimal? pledgeToKeep = null)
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
            case MovementKind.Pledge:
                Sender(movement).Pledge(movement.Amount);
                break;
            case MovementKind.PledgeRelease:
                Receiver(movement).TakeBackPledge(movement.Amount);
                break;
        }

        return null;
    }

    public MovementRefusal? RefusalOf(TokenMovement movement) => movement switch
    {
        _ when !TokenMovement.IsAmount(movement.Amount) => MovementRefusal.InvalidAmount,
        { Kind: MovementKind.Transfer } when movement.FromAccount == movement.ToAccount => MovementRefusal.SameAccount,
        _ when movement.Accounts.Any(accountId => accountsById[accountId].Freeze is not null) => MovementRefusal.AccountFrozen,
        { Kind: MovementKind.Issuance } when audit is not { IsBalanced: true } => MovementRefusal.ReserveOutOfBalance,
        { Kind: MovementKind.Issuance } when Receiver(movement).DollarsAwaitingIssuance < movement.Amount => MovementRefusal.NotEnoughDollarsDeposited,
        { Kind: MovementKind.PledgeRelease } when Receiver(movement).Pledged < movement.Amount => MovementRefusal.NotEnoughTokensPledged,
        { Kind: MovementKind.PledgeRelease } when pledgeToKeep is null => MovementRefusal.MarginNotMeasured,
        { Kind: MovementKind.PledgeRelease } when Receiver(movement).Pledged - movement.Amount < pledgeToKeep => MovementRefusal.PledgeNeededForTheMargin,
        { FromAccount: not null } when Sender(movement).Balance < movement.Amount => MovementRefusal.NotEnoughTokens,
        _ => null,
    };

    private TokenAccount Sender(TokenMovement movement) => accountsById[movement.FromAccount!];

    private TokenAccount Receiver(TokenMovement movement) => accountsById[movement.ToAccount!];
}
