using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class QuoteBlotterOverdueRequestsTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);

    private IQuoteBlotterGrain Desk => fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    private static QuoteStreamView StreamingView(string clientId, DateTimeOffset expiresAt) => new(
        Guid.NewGuid(), clientId, Guid.NewGuid(), "RFSOVERDUE", new DateOnly(2026, 12, 25), 60_000m, "Call", 1m, "Streaming", "Automatic",
        1, 0, 100m, 105m, 7, expiresAt, 102.5, 5m, expiresAt, null, null, 0, 0, null, null, null, [], "Option", []);

    private async Task<QuoteStreamView?> BlotterRowAsync(Guid requestId, Func<QuoteStreamView?, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        await foreach (var views in Desk.WatchAsync(timeout.Token))
        {
            var row = views.FirstOrDefault(view => view.RequestId == requestId);
            if (isExpected(row))
            {
                return row;
            }
        }

        throw new InvalidOperationException("The blotter stopped before the expected row.");
    }

    [Fact]
    public async Task Requests_past_their_expiry_no_longer_count_against_the_open_requests_of_their_client()
    {
        var client = $"client-{Guid.NewGuid():N}";
        var longAgo = TestClock.Current.GetUtcNow().AddHours(-1);
        foreach (var _ in Enumerable.Range(0, 3))
        {
            await Desk.RecordAsync(StreamingView(client, longAgo));
        }

        (await Desk.AdmitAsync(client, 1m)).ShouldBeNull();
    }

    [Fact]
    public async Task Requests_still_within_their_lifetime_count_against_the_open_requests_of_their_client()
    {
        var client = $"client-{Guid.NewGuid():N}";
        var later = TestClock.Current.GetUtcNow().AddHours(1);
        foreach (var _ in Enumerable.Range(0, 3))
        {
            await Desk.RecordAsync(StreamingView(client, later));
        }

        (await Desk.AdmitAsync(client, 1m)).ShouldBe("TooManyOpenStreams");
    }

    [Fact]
    public async Task A_request_shown_open_after_its_expiry_is_described_again_from_the_request_itself()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey("RFSOVERDUE", expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define("RFSOVERDUE", new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("RFSOVERDUE").QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        var opened = await stream.OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, "RFSOVERDUE", expiry, 60_000m, "Call", 1m));
        await stream.CancelAsync();
        await BlotterRowAsync(opened.RequestId, row => row?.Status == "Cancelled");

        await Desk.RecordAsync(opened with { Status = "Streaming", ExpiresAt = TestClock.Current.GetUtcNow().AddHours(-1) });

        (await BlotterRowAsync(opened.RequestId, row => row?.Status != "Streaming"))!.Status.ShouldBe("Cancelled");
    }

    [Fact]
    public async Task A_state_the_blotter_receives_late_never_replaces_the_one_that_followed_it()
    {
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        var opened = await OpenedOnAsync(stream, "RFSLATE");

        var late = GrainCallsHeldForTests.HoldTheNextRecordOf(opened.RequestId);
        var pulled = stream.PullAsync("trader");
        await late.Arrived.WaitAsync(UpdateTimeout, TestContext.Current.CancellationToken);
        var cancelled = stream.CancelAsync();
        while ((await stream.DescribeAsync()).Status != "Cancelled")
        {
            await Task.Yield();
        }

        await Desk.DescribeDeskAsync();
        late.Release();
        await pulled;
        await cancelled;

        (await BlotterRowAsync(opened.RequestId, _ => true)).ShouldNotBeNull().Status.ShouldBe("Cancelled");
    }

    private static async Task<QuoteStreamView> OpenedOnAsync(IQuoteStreamGrain stream, string underlyingSymbol)
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        return await stream.OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, underlyingSymbol, expiry, 60_000m, "Call", 1m));
    }

    [Fact]
    public async Task A_halt_answers_the_trader_without_waiting_for_a_request_whose_silo_does_not_answer()
    {
        var stuck = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        var other = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        var stuckRequest = (await OpenedOnAsync(stuck, "RFSSTUCK")).RequestId;
        await OpenedOnAsync(other, "RFSSTUCK");
        var pull = GrainCallsHeldForTests.HoldTheNextPullOf(stuckRequest);
        try
        {
            await Desk.HaltQuotingAsync("silo stopping", "trader").WaitAsync(UpdateTimeout, TestContext.Current.CancellationToken);

            (await Desk.DescribeDeskAsync()).IsHalted.ShouldBeTrue();
            (await other.DescribeAsync()).Status.ShouldBe("Pulled");
        }
        finally
        {
            pull.Release();
            await Desk.ResumeQuotingAsync("trader");
        }
    }

    [Fact]
    public async Task A_pull_lost_during_a_halt_is_sent_again_until_the_request_is_pulled()
    {
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        var requestId = (await OpenedOnAsync(stream, "RFSLOST")).RequestId;
        var pull = GrainCallsHeldForTests.HoldTheNextPullOf(requestId);
        pull.Lose();
        try
        {
            await Desk.HaltQuotingAsync("silo stopping", "trader");

            (await BlotterRowAsync(requestId, row => row?.Status == "Pulled")).ShouldNotBeNull();
        }
        finally
        {
            await Desk.ResumeQuotingAsync("trader");
        }
    }

    [Fact]
    public async Task Halting_the_desk_forgets_a_followed_request_that_does_not_exist_instead_of_failing()
    {
        var phantom = StreamingView($"client-{Guid.NewGuid():N}", TestClock.Current.GetUtcNow().AddHours(1));
        await Desk.RecordAsync(phantom);
        try
        {
            await Desk.HaltQuotingAsync("phantom request", "trader");

            (await BlotterRowAsync(phantom.RequestId, row => row is null)).ShouldBeNull();
            (await Desk.DescribeDeskAsync()).IsHalted.ShouldBeTrue();
        }
        finally
        {
            await Desk.ResumeQuotingAsync("trader");
        }
    }

    [Fact]
    public async Task A_row_shown_open_after_its_expiry_without_any_request_behind_it_is_forgotten()
    {
        var phantom = StreamingView($"client-{Guid.NewGuid():N}", TestClock.Current.GetUtcNow().AddHours(-1));

        await Desk.RecordAsync(phantom);

        (await BlotterRowAsync(phantom.RequestId, row => row is null)).ShouldBeNull();
    }

    [Fact]
    public async Task A_trader_receives_the_whole_blotter_once_then_only_the_requests_that_changed()
    {
        var expiresAt = TestClock.Current.GetUtcNow().AddMinutes(5);
        var first = StreamingView($"client-{Guid.NewGuid():N}", expiresAt);
        var second = StreamingView($"client-{Guid.NewGuid():N}", expiresAt);
        await Desk.RecordAsync(first);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        await using var changes = Desk.WatchChangesAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);

        (await changes.MoveNextAsync()).ShouldBeTrue();
        changes.Current.IsSnapshot.ShouldBeTrue();
        changes.Current.Changed.ShouldContain(view => view.RequestId == first.RequestId);

        await Desk.RecordAsync(second);
        var secondArrived = await NextChangeHoldingAsync(changes, second.RequestId);
        secondArrived.IsSnapshot.ShouldBeFalse();
        secondArrived.Changed.ShouldNotContain(view => view.RequestId == first.RequestId);

        await Desk.RecordAsync(first with { Status = "Pulled" });
        var firstPulled = await NextChangeHoldingAsync(changes, first.RequestId);
        firstPulled.Changed.Single(view => view.RequestId == first.RequestId).Status.ShouldBe("Pulled");
        firstPulled.Changed.ShouldNotContain(view => view.RequestId == second.RequestId);
    }

    private static async Task<BlotterChanges> NextChangeHoldingAsync(IAsyncEnumerator<BlotterChanges> changes, Guid requestId)
    {
        while (await changes.MoveNextAsync())
        {
            if (changes.Current.Changed.Any(view => view.RequestId == requestId))
            {
                return changes.Current;
            }
        }

        throw new InvalidOperationException("The blotter stopped before the expected change.");
    }
}
