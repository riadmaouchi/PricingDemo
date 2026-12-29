using FsCheck.Xunit;

namespace TokenLedger.Entities.Tests;

public sealed class LedgerPageProperties
{
    private static readonly MovementOrigin Origin = new("alice", DateTimeOffset.UnixEpoch);

    private static readonly string[] AccountIds = ["desk", "gold", "silver"];

    [Property(MaxTest = 300)]
    public void Whatever_is_asked_every_token_stays_backed_by_a_dollar_and_no_balance_is_negative((byte Kind, byte From, byte To, short Cents)[] requests)
    {
        TokenAccount[] accounts = [.. AccountIds.Select(id => new TokenAccount(id))];
        var reserve = new TokenReserve();
        var (dollars, tokens) = (0m, 0m);
        foreach (var (kind, from, to, cents) in requests)
        {
            var movement = MovementOf((MovementKind)(kind % 6), AccountIds[from % 3], AccountIds[to % 3], cents / 100m);
            if (new LedgerPage(accounts, reserve, AuditOf(accounts, reserve, dollars, tokens), pledgeToKeep: 0m).Record(movement) is null)
            {
                dollars += movement.Kind switch { MovementKind.Deposit => movement.Amount, MovementKind.Redemption => -movement.Amount, _ => 0m };
                tokens += movement.Kind switch { MovementKind.Issuance => movement.Amount, MovementKind.Redemption => -movement.Amount, _ => 0m };
            }

            AuditOf(accounts, reserve, dollars, tokens).IsBalanced.ShouldBeTrue();
            reserve.TokensInCirculation.ShouldBeLessThanOrEqualTo(reserve.Dollars);
            accounts.ShouldAllBe(account => account.Balance >= 0m && account.Pledged >= 0m && account.DollarsAwaitingIssuance >= 0m);
        }
    }

    private static TokenMovement MovementOf(MovementKind kind, string from, string to, decimal amount) => kind switch
    {
        MovementKind.Deposit => TokenMovement.Deposit(Guid.NewGuid(), to, amount, Origin),
        MovementKind.Issuance => TokenMovement.Issuance(Guid.NewGuid(), to, amount, Origin),
        MovementKind.Transfer => TokenMovement.Transfer(Guid.NewGuid(), from, to, amount, Origin),
        MovementKind.Pledge => TokenMovement.Pledge(Guid.NewGuid(), from, amount, Origin),
        MovementKind.PledgeRelease => TokenMovement.PledgeRelease(Guid.NewGuid(), to, amount, Origin),
        _ => TokenMovement.Redemption(Guid.NewGuid(), from, amount, Origin),
    };

    private static ReserveAudit AuditOf(TokenAccount[] accounts, TokenReserve reserve, decimal dollars, decimal tokens) =>
        new(reserve.Dollars, reserve.TokensInCirculation, accounts.Sum(account => account.Balance + account.Pledged), accounts.Sum(account => account.DollarsAwaitingIssuance), dollars, tokens);
}
