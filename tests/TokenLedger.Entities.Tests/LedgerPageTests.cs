namespace TokenLedger.Entities.Tests;

public sealed class LedgerPageTests
{
    private static readonly MovementOrigin Origin = new("alice", new DateTimeOffset(2026, 12, 28, 18, 0, 0, TimeSpan.Zero));

    private static readonly ReserveAudit Balanced = new(100m, 60m, 60m, 40m, 100m, 60m);

    private readonly TokenAccount client = new("client", 60m, 40m);
    private readonly TokenAccount desk = new("desk");
    private readonly TokenReserve reserve = new(100m, 60m);

    [Fact]
    public void A_deposit_waits_for_its_tokens_and_grows_the_reserve_only()
    {
        PageWith(Balanced).Record(TokenMovement.Deposit(Guid.NewGuid(), "client", 25.5m, Origin)).ShouldBeNull();

        StateOfTheLedger().ShouldBe((60m, 65.5m, 0m, 125.5m, 60m));
    }

    [Fact]
    public void Tokens_are_issued_up_to_the_dollars_deposited_and_never_one_unit_more()
    {
        PageWith(Balanced).Record(TokenMovement.Issuance(Guid.NewGuid(), "client", 40.000001m, Origin)).ShouldBe(MovementRefusal.NotEnoughDollarsDeposited);
        StateOfTheLedger().ShouldBe((60m, 40m, 0m, 100m, 60m));

        PageWith(Balanced).Record(TokenMovement.Issuance(Guid.NewGuid(), "client", 40m, Origin)).ShouldBeNull();
        StateOfTheLedger().ShouldBe((100m, 0m, 0m, 100m, 100m));
    }

    [Fact]
    public void A_transfer_moves_tokens_and_leaves_the_reserve_alone()
    {
        PageWith(Balanced).Record(TokenMovement.Transfer(Guid.NewGuid(), "client", "desk", 60m, Origin)).ShouldBeNull();

        StateOfTheLedger().ShouldBe((0m, 40m, 60m, 100m, 60m));
    }

    [Fact]
    public void A_redemption_destroys_the_tokens_and_pays_as_many_dollars()
    {
        PageWith(Balanced).Record(TokenMovement.Redemption(Guid.NewGuid(), "client", 60m, Origin)).ShouldBeNull();

        StateOfTheLedger().ShouldBe((0m, 40m, 0m, 40m, 0m));
    }

    [Fact]
    public void Nobody_sends_nor_redeems_more_than_they_hold()
    {
        PageWith(Balanced).Record(TokenMovement.Transfer(Guid.NewGuid(), "client", "desk", 60.01m, Origin)).ShouldBe(MovementRefusal.NotEnoughTokens);
        PageWith(Balanced).Record(TokenMovement.Redemption(Guid.NewGuid(), "client", 60.01m, Origin)).ShouldBe(MovementRefusal.NotEnoughTokens);

        StateOfTheLedger().ShouldBe((60m, 40m, 0m, 100m, 60m));
    }

    [Fact]
    public void A_gap_in_the_reserve_stops_the_issuance_and_nothing_else()
    {
        var gap = Balanced with { ReserveDollars = 99m };

        PageWith(gap).Record(TokenMovement.Issuance(Guid.NewGuid(), "client", 1m, Origin)).ShouldBe(MovementRefusal.ReserveOutOfBalance);
        PageWith(gap).Record(TokenMovement.Deposit(Guid.NewGuid(), "client", 1m, Origin)).ShouldBeNull();
        PageWith(gap).Record(TokenMovement.Transfer(Guid.NewGuid(), "client", "desk", 1m, Origin)).ShouldBeNull();
        PageWith(gap).Record(TokenMovement.Redemption(Guid.NewGuid(), "client", 1m, Origin)).ShouldBeNull();
    }

    [Fact]
    public void A_reserve_nobody_audited_issues_nothing() =>
        new LedgerPage([client, desk], reserve).Record(TokenMovement.Issuance(Guid.NewGuid(), "client", 1m, Origin)).ShouldBe(MovementRefusal.ReserveOutOfBalance);

    [Fact]
    public void An_account_never_pays_itself() =>
        PageWith(Balanced).Record(TokenMovement.Transfer(Guid.NewGuid(), "client", "client", 1m, Origin)).ShouldBe(MovementRefusal.SameAccount);

    [Fact]
    public void An_amount_that_is_not_one_is_refused_before_anything_moves()
    {
        PageWith(Balanced).Record(TokenMovement.Deposit(Guid.NewGuid(), "client", -1m, Origin)).ShouldBe(MovementRefusal.InvalidAmount);

        StateOfTheLedger().ShouldBe((60m, 40m, 0m, 100m, 60m));
    }

    private LedgerPage PageWith(ReserveAudit audit) => new([client, desk], reserve, audit);

    private (decimal Client, decimal Awaiting, decimal Desk, decimal Dollars, decimal Tokens) StateOfTheLedger() =>
        (client.Balance, client.DollarsAwaitingIssuance, desk.Balance, reserve.Dollars, reserve.TokensInCirculation);
}
