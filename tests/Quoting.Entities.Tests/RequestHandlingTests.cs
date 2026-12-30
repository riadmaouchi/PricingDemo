namespace Quoting.Entities.Tests;

public sealed class RequestHandlingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 11, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, QuotedRight.Call);

    private static QuoteStream Requested() =>
        new(Guid.NewGuid(), "client-1", ChristmasCall, 1m, Now, streamLifetime: TimeSpan.FromMinutes(2), quoteValidity: TimeSpan.FromSeconds(2));

    [Fact]
    public void A_request_is_taken_on_handed_over_and_released_each_change_with_its_author()
    {
        var stream = Requested();
        stream.HandledBy.ShouldBeNull();

        stream.Assign("alice", Now.AddSeconds(1), "alice").ShouldBeTrue();
        stream.HandledBy.ShouldBe("alice");
        stream.Assign("bob", Now.AddSeconds(2), "alice").ShouldBeTrue();
        stream.HandledBy.ShouldBe("bob");
        stream.Assign(null, Now.AddSeconds(3), "bob").ShouldBeTrue();
        stream.HandledBy.ShouldBeNull();

        stream.Decisions.Skip(1).ShouldBe(
        [
            new StreamDecision(Now.AddSeconds(1), "alice", StreamDecisionKind.TakenOn, ""),
            new StreamDecision(Now.AddSeconds(2), "alice", StreamDecisionKind.HandedOver, "bob"),
            new StreamDecision(Now.AddSeconds(3), "bob", StreamDecisionKind.Released, ""),
        ]);
    }

    [Fact]
    public void Nothing_is_recorded_when_nothing_changes_or_once_the_request_is_over()
    {
        var stream = Requested();
        stream.Assign(" ", Now, "alice").ShouldBeFalse();
        stream.Assign("alice", Now, "alice").ShouldBeTrue();
        stream.Assign("alice", Now.AddSeconds(1), "bob").ShouldBeFalse();
        stream.Decisions.Count.ShouldBe(2);

        stream.Assign("bob", Now.AddMinutes(2), "bob").ShouldBeFalse();
        stream.HandledBy.ShouldBe("alice");
        var rejected = Requested();
        rejected.Reject("too large", Now);
        rejected.Assign("alice", Now, "alice").ShouldBeFalse();
        rejected.HandledBy.ShouldBeNull();
    }

    [Fact]
    public void Taking_a_request_on_leaves_its_price_and_its_automatic_pricing_as_they_are()
    {
        var stream = Requested();
        var quote = stream.Reprice(new OptionPricingInputs(3_600, 5m, ScreenMarket.None), Now);

        stream.Assign("alice", Now, "alice");

        stream.CurrentQuote.ShouldBe(quote);
        stream.IsPricedOnlyBy(QuoteStream.Desk).ShouldBeTrue();
    }

    [Fact]
    public void A_restored_request_is_still_handled_by_the_same_trader()
    {
        var stream = Requested();
        stream.Assign("alice", Now, "alice");

        QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2)).HandledBy.ShouldBe("alice");
    }
}
