using Microsoft.Extensions.Time.Testing;
using TokenLedger.Entities;

namespace TokenLedger.UseCases.Tests;

public sealed class MoveTokensTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 19, 0, 0, TimeSpan.Zero);

    private static readonly LedgerPerson Alice = new("subject-1", "alice");

    private readonly MarginsForTests margins = new();
    private readonly TokenLedgerForTests ledger;
    private readonly MoveTokens move;

    public MoveTokensTests()
    {
        ledger = margins.Ledger;
        move = new MoveTokens(ledger, margins.Measure, new FakeTimeProvider(Now));
    }

    [Fact]
    public async Task Each_movement_reaches_the_ledger_with_its_author_and_its_instant()
    {
        var movementId = Guid.NewGuid();

        await move.DepositAsync(movementId, "client-1", 3m, "alice", TestContext.Current.CancellationToken);
        await move.TransferAsync(movementId, "client-1", "desk", 1m, "alice", "premium", TestContext.Current.CancellationToken);
        await move.RedeemAsync(movementId, "desk", 1m, "alice", TestContext.Current.CancellationToken);
        await move.PledgeAsync(movementId, "client-1", 1m, "alice", TestContext.Current.CancellationToken);
        await move.ReleasePledgeAsync(movementId, "client-1", 1m, "alice", TestContext.Current.CancellationToken);

        ledger.Asked.ShouldBe(
        [
            TokenMovement.Deposit(movementId, "client-1", 3m, new MovementOrigin("alice", Now)),
            TokenMovement.Transfer(movementId, "client-1", "desk", 1m, new MovementOrigin("alice", Now, "premium")),
            TokenMovement.Redemption(movementId, "desk", 1m, new MovementOrigin("alice", Now)),
            TokenMovement.Pledge(movementId, "client-1", 1m, new MovementOrigin("alice", Now)),
            TokenMovement.PledgeRelease(movementId, "client-1", 1m, new MovementOrigin("alice", Now)),
        ]);
    }

    [Fact]
    public async Task A_release_tells_the_ledger_what_the_margin_still_needs_and_when_it_is_unknown()
    {
        margins.Peg.Status = PegStatus.Strained;
        margins.Holds("client-1", -1m, 95m);
        margins.Holds("client-2", -1m);

        await move.ReleasePledgeAsync(Guid.NewGuid(), "client-1", 1m, "alice", TestContext.Current.CancellationToken);
        await move.ReleasePledgeAsync(Guid.NewGuid(), "client-2", 1m, "alice", TestContext.Current.CancellationToken);
        await move.ReleasePledgeAsync(Guid.NewGuid(), "client-3", 1m, "alice", TestContext.Current.CancellationToken);

        ledger.PledgesToKeep.ShouldBe([100m, null, 0m]);
    }

    [Fact]
    public async Task An_amount_that_is_not_one_never_reaches_the_ledger()
    {
        var outcome = await move.DepositAsync(Guid.NewGuid(), "client-1", 0m, "alice", TestContext.Current.CancellationToken);

        outcome.ShouldBe(MovementOutcome.Refused(MovementRefusal.InvalidAmount));
        (await move.IssueAsync(Guid.NewGuid(), "client-1", 0m, Alice, TestContext.Current.CancellationToken)).ShouldBe(MovementOutcome.Refused(MovementRefusal.InvalidAmount));
        ledger.Asked.ShouldBeEmpty();
        ledger.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_issuance_is_asked_with_the_person_who_wants_it_and_listed_for_a_day()
    {
        var movementId = Guid.NewGuid();
        var asked = new IssuanceRequest(movementId, "client-1", 2m, Alice, Now);

        var outcome = await move.IssueAsync(movementId, "client-1", 2m, Alice, TestContext.Current.CancellationToken);

        (outcome.AwaitsApproval, outcome.ChangesTheLedger).ShouldBe((true, false));
        ledger.Requests.ShouldBe([asked]);
        (await new BrowseIssuanceRequests(ledger, new FakeTimeProvider(Now)).ListOpenAsync(TestContext.Current.CancellationToken)).ShouldBe([asked]);
        ledger.RequestsReadAfter.ShouldBe([Now.AddDays(-1)]);
    }

    [Fact]
    public void Only_a_movement_recorded_now_changes_the_ledger()
    {
        var movement = TokenMovement.Deposit(Guid.NewGuid(), "client-1", 3m, new MovementOrigin("alice", Now));

        MovementOutcome.Of(movement).ChangesTheLedger.ShouldBeTrue();
        MovementOutcome.Repeated(movement, movement).ChangesTheLedger.ShouldBeFalse();
        MovementOutcome.Refused(MovementRefusal.AccountFrozen).ChangesTheLedger.ShouldBeFalse();
    }

    [Fact]
    public void A_movement_asked_again_is_answered_as_recorded_and_another_under_its_identifier_is_refused()
    {
        var recorded = TokenMovement.Deposit(Guid.NewGuid(), "client-1", 3m, new MovementOrigin("alice", Now));

        MovementOutcome.Repeated(TokenMovement.Deposit(recorded.MovementId, "client-1", 3m, new MovementOrigin("bob", Now.AddHours(1))), recorded)
            .ShouldBe(new MovementOutcome(recorded, null, WasAlreadyRecorded: true));
        MovementOutcome.Repeated(TokenMovement.Deposit(recorded.MovementId, "client-1", 4m, recorded.Origin), recorded)
            .ShouldBe(MovementOutcome.Refused(MovementRefusal.MovementIdAlreadyUsed));
    }
}
