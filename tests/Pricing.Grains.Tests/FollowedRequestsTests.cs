using Quoting.Contracts;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class FollowedRequestsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    private static QuoteStreamView ViewOf(string status, DateTimeOffset expiresAt, string clientId = "client-1", Guid? requestId = null) =>
        new(requestId ?? Guid.NewGuid(), clientId, Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, "Call", 10m, status, "Automatic", 2, 0,
            3_590m, 3_615m, 1, Now.AddSeconds(2), 3_601.3, 5m, expiresAt, null, null, 2, 1, 3_600m, 3_620m,
            null, [], "Option", []);

    [Fact]
    public void A_request_is_new_the_first_time_it_is_recorded_only()
    {
        var followed = new FollowedRequests();
        var view = ViewOf("Streaming", Now.AddMinutes(2));

        followed.Record(view, Now).ShouldBeTrue();
        followed.Record(view with { QuoteVersion = 2 }, Now).ShouldBeFalse();
        followed.Follows(view.RequestId).ShouldBeTrue();
        followed.Views.ShouldHaveSingleItem().QuoteVersion.ShouldBe(2);

        followed.Forget(view.RequestId);

        followed.Follows(view.RequestId).ShouldBeFalse();
        followed.RequestIds.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Streaming", true)]
    [InlineData("Pulled", true)]
    [InlineData("Traded", false)]
    [InlineData("Expired", false)]
    [InlineData("Rejected", false)]
    public void Only_streaming_and_pulled_requests_are_open(string status, bool isOpen) =>
        FollowedRequests.IsOpen(ViewOf(status, Now.AddMinutes(2))).ShouldBe(isOpen);

    [Fact]
    public void A_client_counts_its_open_requests_until_the_instant_they_expire()
    {
        var followed = new FollowedRequests();
        followed.Record(ViewOf("Streaming", Now.AddSeconds(1)), Now);
        followed.Record(ViewOf("Pulled", Now.AddMinutes(1)), Now);
        followed.Record(ViewOf("Streaming", Now), Now);
        followed.Record(ViewOf("Traded", Now.AddMinutes(1)), Now);
        followed.Record(ViewOf("Streaming", Now.AddMinutes(1), clientId: "client-2"), Now);

        followed.OpenStreamsOf("client-1", Now).ShouldBe(2);
        followed.OpenStreamsOf("client-1", Now.AddSeconds(1)).ShouldBe(1);
        followed.OpenStreamsOf("client-2", Now).ShouldBe(1);
        followed.OpenStreamsOf("client-3", Now).ShouldBe(0);
    }

    [Fact]
    public void A_request_still_open_past_its_expiry_and_the_grace_is_overdue()
    {
        var followed = new FollowedRequests();
        var grace = TimeSpan.FromSeconds(10);
        var overdue = ViewOf("Streaming", Now.AddSeconds(-11));
        var withinGrace = ViewOf("Pulled", Now.AddSeconds(-10));
        var settled = ViewOf("Expired", Now.AddMinutes(-5));
        foreach (var view in new[] { overdue, withinGrace, settled })
        {
            followed.Record(view, Now);
        }

        followed.OverdueAt(Now, grace).ShouldBe([overdue.RequestId]);
        followed.OverdueAt(Now.AddTicks(1), grace).ShouldBe([overdue.RequestId, withinGrace.RequestId], ignoreOrder: true);
    }

    [Fact]
    public void Settled_requests_recorded_before_the_threshold_are_forgotten_and_open_ones_are_kept()
    {
        var followed = new FollowedRequests();
        var oldSettled = ViewOf("Traded", Now);
        var recentSettled = ViewOf("Cancelled", Now);
        var oldOpen = ViewOf("Streaming", Now.AddMinutes(10));
        followed.Record(oldSettled, Now.AddMinutes(-6));
        followed.Record(recentSettled, Now.AddMinutes(-5));
        followed.Record(oldOpen, Now.AddMinutes(-6));

        followed.ForgetSettledBefore(Now.AddMinutes(-5)).ShouldBeTrue();

        followed.RequestIds.ShouldBe([recentSettled.RequestId, oldOpen.RequestId], ignoreOrder: true);
        followed.ForgetSettledBefore(Now.AddMinutes(-5)).ShouldBeFalse();
    }

    [Fact]
    public void Only_streaming_requests_are_pulled_when_the_desk_halts()
    {
        var followed = new FollowedRequests();
        var streaming = ViewOf("Streaming", Now.AddMinutes(1));
        followed.Record(streaming, Now);
        followed.Record(ViewOf("Pulled", Now.AddMinutes(1)), Now);
        followed.Record(ViewOf("Traded", Now.AddMinutes(1)), Now);

        followed.StreamingRequests().ShouldBe([streaming.RequestId]);
    }

    [Fact]
    public void A_watcher_gets_a_snapshot_first_then_only_what_changed_or_was_forgotten()
    {
        var followed = new FollowedRequests();
        var kept = ViewOf("Streaming", Now.AddMinutes(1));
        var repriced = ViewOf("Streaming", Now.AddMinutes(1));
        var forgotten = ViewOf("Traded", Now.AddMinutes(1));
        foreach (var view in new[] { kept, repriced, forgotten })
        {
            followed.Record(view, Now);
        }

        var snapshot = followed.ChangesSince(null);
        var seen = followed.Snapshot();
        var newPrice = repriced with { QuoteVersion = 2 };
        followed.Record(newPrice, Now);
        followed.Forget(forgotten.RequestId);
        var changes = followed.ChangesSince(seen);

        (snapshot.IsSnapshot, snapshot.Changed.Length, snapshot.Removed.Length).ShouldBe((true, 3, 0));
        changes.IsSnapshot.ShouldBeFalse();
        changes.Changed.ShouldBe([newPrice]);
        changes.Removed.ShouldBe([forgotten.RequestId]);
        followed.ChangesSince(followed.Snapshot()).ShouldSatisfyAllConditions(
            nothing => nothing.Changed.ShouldBeEmpty(),
            nothing => nothing.Removed.ShouldBeEmpty());
    }
}
