namespace TokenLedger.Entities.Tests;

public sealed class TokenMovementTests
{
    private static readonly MovementOrigin Origin = new("alice", DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData("0.000001", true)]
    [InlineData("1000000000", true)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("0.0000001", false)]
    [InlineData("1000000000.000001", false)]
    public void An_amount_is_positive_bounded_and_has_six_decimals_at_most(string amount, bool expected) =>
        TokenMovement.IsAmount(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(expected);

    [Fact]
    public void The_accounts_of_a_transfer_are_always_named_in_the_same_order()
    {
        TokenMovement.Transfer(Guid.NewGuid(), "silver", "desk", 1m, Origin).Accounts.ShouldBe(["desk", "silver"]);
        TokenMovement.Transfer(Guid.NewGuid(), "desk", "silver", 1m, Origin).Accounts.ShouldBe(["desk", "silver"]);
        TokenMovement.Redemption(Guid.NewGuid(), "desk", 1m, Origin).Accounts.ShouldBe(["desk"]);
    }

    [Fact]
    public void Every_movement_but_a_transfer_changes_the_reserve()
    {
        TokenMovement.Transfer(Guid.NewGuid(), "a", "b", 1m, Origin).ChangesTheReserve.ShouldBeFalse();
        TokenMovement.Deposit(Guid.NewGuid(), "a", 1m, Origin).ChangesTheReserve.ShouldBeTrue();
        TokenMovement.Issuance(Guid.NewGuid(), "a", 1m, Origin).ChangesTheReserve.ShouldBeTrue();
        TokenMovement.Redemption(Guid.NewGuid(), "a", 1m, Origin).ChangesTheReserve.ShouldBeTrue();
    }

    [Fact]
    public void A_movement_sent_again_says_the_same_whoever_sends_it_and_whenever()
    {
        var sent = TokenMovement.Transfer(Guid.NewGuid(), "a", "b", 1m, Origin);

        sent.SaysTheSameAs(TokenMovement.Transfer(sent.MovementId, "a", "b", 1.00m, new MovementOrigin("bob", Origin.RequestedAt.AddMinutes(1)))).ShouldBeTrue();
        sent.SaysTheSameAs(TokenMovement.Transfer(sent.MovementId, "a", "b", 2m, Origin)).ShouldBeFalse();
        sent.SaysTheSameAs(TokenMovement.Transfer(sent.MovementId, "b", "a", 1m, Origin)).ShouldBeFalse();
        TokenMovement.Deposit(sent.MovementId, "a", 1m, Origin).SaysTheSameAs(TokenMovement.Issuance(sent.MovementId, "a", 1m, Origin)).ShouldBeFalse();
    }
}
