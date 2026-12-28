namespace TokenLedger.Entities.Tests;

public sealed class AccountFreezeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 18, 0, 0, TimeSpan.Zero);
    private static readonly LedgerPerson Alice = new("subject-1", "alice");
    private static readonly AccountFreeze Freeze = new("suspicious orders", Alice, Now);

    [Fact]
    public void An_account_is_frozen_once_and_released_by_somebody_else_only()
    {
        var account = new TokenAccount("client");

        account.LiftFreeze(Alice).ShouldBe(FreezeRefusal.NotFrozen);
        account.FreezeWith(Freeze).ShouldBeNull();
        account.FreezeWith(Freeze with { Reason = "again" }).ShouldBe(FreezeRefusal.AlreadyFrozen);
        account.Freeze.ShouldBe(Freeze);
        account.LiftFreeze(Alice with { Name = "another name of alice" }).ShouldBe(FreezeRefusal.SameTrader);
        account.Freeze.ShouldBe(Freeze);
        account.LiftFreeze(new LedgerPerson("subject-2", "alice")).ShouldBeNull();
        account.Freeze.ShouldBeNull();
    }

    [Theory]
    [InlineData(MovementKind.Deposit)]
    [InlineData(MovementKind.Issuance)]
    [InlineData(MovementKind.Transfer)]
    [InlineData(MovementKind.Redemption)]
    [InlineData(MovementKind.Pledge)]
    [InlineData(MovementKind.PledgeRelease)]
    public void No_movement_touches_a_frozen_account_and_its_balance_stays(MovementKind kind)
    {
        var client = new TokenAccount("client", 60m, 40m, 10m, Freeze);
        var page = new LedgerPage([client, new TokenAccount("desk")], new TokenReserve(110m, 70m), new ReserveAudit(110m, 70m, 70m, 40m, 110m, 70m), pledgeToKeep: 0m);

        page.Record(MovementOf(kind)).ShouldBe(MovementRefusal.AccountFrozen);

        (client.Balance, client.DollarsAwaitingIssuance, client.Pledged).ShouldBe((60m, 40m, 10m));
    }

    [Fact]
    public void Tokens_do_not_enter_a_frozen_account_either()
    {
        var page = new LedgerPage([new TokenAccount("client", 60m), new TokenAccount("desk", freeze: Freeze)], new TokenReserve(60m, 60m), null, null);

        page.RefusalOf(MovementOf(MovementKind.Transfer)).ShouldBe(MovementRefusal.AccountFrozen);
    }

    private static TokenMovement MovementOf(MovementKind kind)
    {
        var origin = new MovementOrigin("alice", Now);
        return kind switch
        {
            MovementKind.Deposit => TokenMovement.Deposit(Guid.NewGuid(), "client", 1m, origin),
            MovementKind.Issuance => TokenMovement.Issuance(Guid.NewGuid(), "client", 1m, origin),
            MovementKind.Transfer => TokenMovement.Transfer(Guid.NewGuid(), "client", "desk", 1m, origin),
            MovementKind.Pledge => TokenMovement.Pledge(Guid.NewGuid(), "client", 1m, origin),
            MovementKind.PledgeRelease => TokenMovement.PledgeRelease(Guid.NewGuid(), "client", 1m, origin),
            _ => TokenMovement.Redemption(Guid.NewGuid(), "client", 1m, origin),
        };
    }
}
