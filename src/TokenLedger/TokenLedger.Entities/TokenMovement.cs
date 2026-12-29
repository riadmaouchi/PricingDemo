namespace TokenLedger.Entities;

public enum MovementKind
{
    Deposit,
    Issuance,
    Transfer,
    Redemption,
    Pledge,
    PledgeRelease,
}

public sealed record TokenMovement
{
    public const int Decimals = 6;

    public const decimal LargestAmount = 1_000_000_000m;

    private TokenMovement(Guid movementId, MovementKind kind, string? fromAccount, string? toAccount, decimal amount, MovementOrigin origin)
    {
        MovementId = movementId;
        Kind = kind;
        FromAccount = fromAccount;
        ToAccount = toAccount;
        Amount = amount;
        Origin = origin;
    }

    public Guid MovementId { get; }

    public MovementKind Kind { get; }

    public string? FromAccount { get; }

    public string? ToAccount { get; }

    public decimal Amount { get; }

    public MovementOrigin Origin { get; }

    public IEnumerable<string> Accounts => new[] { FromAccount, ToAccount }.OfType<string>().Order(StringComparer.Ordinal);

    public bool ChangesTheReserve => Kind is MovementKind.Deposit or MovementKind.Issuance or MovementKind.Redemption;

    public static TokenMovement Deposit(Guid movementId, string account, decimal dollars, MovementOrigin origin) =>
        new(movementId, MovementKind.Deposit, null, account, dollars, origin);

    public static TokenMovement Issuance(Guid movementId, string account, decimal amount, MovementOrigin origin) =>
        new(movementId, MovementKind.Issuance, null, account, amount, origin);

    public static TokenMovement Transfer(Guid movementId, string fromAccount, string toAccount, decimal amount, MovementOrigin origin) =>
        new(movementId, MovementKind.Transfer, fromAccount, toAccount, amount, origin);

    public static TokenMovement Redemption(Guid movementId, string account, decimal amount, MovementOrigin origin) =>
        new(movementId, MovementKind.Redemption, account, null, amount, origin);

    public static TokenMovement Pledge(Guid movementId, string account, decimal amount, MovementOrigin origin) =>
        new(movementId, MovementKind.Pledge, account, null, amount, origin);

    public static TokenMovement PledgeRelease(Guid movementId, string account, decimal amount, MovementOrigin origin) =>
        new(movementId, MovementKind.PledgeRelease, null, account, amount, origin);

    public static bool IsAmount(decimal amount) =>
        amount is > 0m and <= LargestAmount && decimal.Round(amount, Decimals) == amount;

    public bool SaysTheSameAs(TokenMovement other) =>
        (Kind, FromAccount, ToAccount, Amount) == (other.Kind, other.FromAccount, other.ToAccount, other.Amount);
}

public sealed record MovementOrigin(string RequestedBy, DateTimeOffset RequestedAt, string? Reference = null, string? ApprovedBy = null);
