namespace TokenLedger.Entities.Tests;

public sealed class PledgeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 3, 0, 0, TimeSpan.Zero);
    private static readonly MovementOrigin Origin = new("alice", Now);

    private readonly TokenAccount client = new("client", 60m, 0m, 40m);

    private MovementRefusal? Record(TokenMovement movement, decimal? pledgeToKeep = null) =>
        new LedgerPage([client], new TokenReserve(100m, 100m), null, pledgeToKeep).Record(movement);

    private static TokenMovement Release(decimal amount) => TokenMovement.PledgeRelease(Guid.NewGuid(), "client", amount, Origin);

    [Fact]
    public void Pledged_tokens_leave_the_balance_and_stay_in_the_account()
    {
        var pledge = TokenMovement.Pledge(Guid.NewGuid(), "client", 60m, Origin);

        Record(pledge).ShouldBeNull();

        (client.Balance, client.Pledged).ShouldBe((0m, 100m));
        pledge.ChangesTheReserve.ShouldBeFalse();
        Release(1m).ChangesTheReserve.ShouldBeFalse();
    }

    [Fact]
    public void Nobody_pledges_more_than_they_hold()
    {
        Record(TokenMovement.Pledge(Guid.NewGuid(), "client", 60.000001m, Origin)).ShouldBe(MovementRefusal.NotEnoughTokens);

        (client.Balance, client.Pledged).ShouldBe((60m, 40m));
    }

    [Fact]
    public void A_pledge_is_released_down_to_what_the_margin_needs_and_never_below()
    {
        Record(Release(10.000001m), pledgeToKeep: 30m).ShouldBe(MovementRefusal.PledgeNeededForTheMargin);
        Record(Release(10m), pledgeToKeep: 30m).ShouldBeNull();

        (client.Balance, client.Pledged).ShouldBe((70m, 30m));
    }

    [Fact]
    public void A_pledge_is_never_released_beyond_itself_nor_while_the_margin_is_unknown()
    {
        Record(Release(40.000001m), pledgeToKeep: 0m).ShouldBe(MovementRefusal.NotEnoughTokensPledged);
        Record(Release(1m)).ShouldBe(MovementRefusal.MarginNotMeasured);
        (client.Balance, client.Pledged).ShouldBe((60m, 40m));

        Record(Release(40m), pledgeToKeep: 0m).ShouldBeNull();
        (client.Balance, client.Pledged).ShouldBe((100m, 0m));
    }

    [Theory]
    [InlineData(60, 0)]
    [InlineData(75.5, 15.5)]
    [InlineData(100, 40)]
    [InlineData(100.5, 0)]
    public void The_pledge_pays_what_the_balance_cannot_at_expiry_and_only_when_it_is_enough(double owed, double used)
    {
        var result = new ExpiryResult("client", new DeliveredOption(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, "Call"), -1m, (decimal)owed);

        var release = result.PledgeUsedAt(client, Now);

        (release?.Amount ?? 0m).ShouldBe((decimal)used);
        (release is null).ShouldBe(used == 0);
        if (release is not null)
        {
            (release.Kind, release.ToAccount, release.Origin).ShouldBe(
                (MovementKind.PledgeRelease, "client", new MovementOrigin("settlement", Now, $"result {result.Option.OptionId}")));
        }
    }
}
