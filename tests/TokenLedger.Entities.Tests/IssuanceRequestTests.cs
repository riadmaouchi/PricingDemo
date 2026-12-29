namespace TokenLedger.Entities.Tests;

public sealed class IssuanceRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 18, 0, 0, TimeSpan.Zero);
    private static readonly LedgerPerson Bob = new("subject-2", "bob");
    private static readonly IssuanceRequest Kept = new(Guid.NewGuid(), "client", 800m, new LedgerPerson("subject-1", "alice"), Now);

    [Fact]
    public void An_issuance_nobody_asked_for_yet_is_a_request() =>
        Kept.StepAfter(null).ShouldBe(IssuanceStep.Requested);

    [Fact]
    public void The_same_person_never_approves_its_own_request_even_under_another_name()
    {
        Kept.StepAfter(Kept).ShouldBe(IssuanceStep.AwaitsAnotherPerson);
        (Kept with { RequestedBy = new LedgerPerson("subject-1", "bob") }).StepAfter(Kept).ShouldBe(IssuanceStep.AwaitsAnotherPerson);
        (Kept.MayBeApprovedBy(Kept.RequestedBy), Kept.MayBeApprovedBy(Bob)).ShouldBe((false, true));
    }

    [Fact]
    public void Another_person_approves_what_was_asked_and_nothing_else()
    {
        (Kept with { RequestedBy = Bob }).StepAfter(Kept).ShouldBe(IssuanceStep.Approved);
        (Kept with { RequestedBy = Bob, Amount = 800.01m }).StepAfter(Kept).ShouldBe(IssuanceStep.SaysSomethingElse);
        (Kept with { RequestedBy = Bob, AccountId = "desk" }).StepAfter(Kept).ShouldBe(IssuanceStep.SaysSomethingElse);
    }

    [Fact]
    public void A_request_older_than_a_day_is_asked_again_and_not_approved()
    {
        (Kept with { RequestedBy = Bob, RequestedAt = Now.AddDays(1).AddTicks(-1) }).StepAfter(Kept).ShouldBe(IssuanceStep.Approved);
        (Kept with { RequestedBy = Bob, RequestedAt = Now.AddDays(1) }).StepAfter(Kept).ShouldBe(IssuanceStep.Requested);
    }

    [Fact]
    public void The_issuance_keeps_who_asked_and_who_approved()
    {
        Kept.Movement.ShouldBe(TokenMovement.Issuance(Kept.MovementId, "client", 800m, new MovementOrigin("alice", Now)));
        Kept.ApprovedWith(Kept with { RequestedBy = Bob, RequestedAt = Now.AddHours(1) })
            .ShouldBe(TokenMovement.Issuance(Kept.MovementId, "client", 800m, new MovementOrigin("alice", Now.AddHours(1), ApprovedBy: "bob")));
    }

    [Fact]
    public void The_decision_log_reads_who_did_what_to_which_account()
    {
        LedgerDecision.OfRequest(Kept).ShouldBe(new LedgerDecision("TokenIssuanceRequested", Now, "alice", "client", "none", "800 tokens to client requested"));
        LedgerDecision.OfApproval(Kept.ApprovedWith(Kept with { RequestedBy = Bob, RequestedAt = Now.AddHours(1), Amount = 800m }))
            .ShouldBe(new LedgerDecision("TokenIssuanceApproved", Now.AddHours(1), "bob", "client", "requested by alice", "800 tokens to client"));
        var frozen = new FrozenAccount("client", new AccountFreeze("suspicious orders", Bob, Now));
        LedgerDecision.OfFreeze(frozen).ShouldBe(new LedgerDecision("TokenAccountFrozen", Now, "bob", "client", "client open", "client frozen", "suspicious orders"));
        LedgerDecision.OfLiftedFreeze(frozen, Now.AddHours(2), Kept.RequestedBy, "orders checked")
            .ShouldBe(new LedgerDecision("TokenAccountReleased", Now.AddHours(2), "alice", "client", "client frozen by bob", "client open", "orders checked"));
    }

    [Fact]
    public void An_amount_with_decimals_is_told_with_a_point_whatever_the_culture() =>
        LedgerDecision.OfRequest(Kept with { Amount = 1234.5m }).After.ShouldBe("1234.5 tokens to client requested");
}
