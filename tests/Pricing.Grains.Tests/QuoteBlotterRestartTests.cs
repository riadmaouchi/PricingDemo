using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class QuoteBlotterRestartTests(PricingClusterFixture fixture)
{
    private const string Underlying = "RFSDESKBACK";
    private const int Restarts = 10;
    private const int RequestsReportedMeanwhile = 5;
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);

    private async Task<QuoteStreamView> OpenRequestAsync()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(Underlying, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(Underlying, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(Underlying).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        return await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid())
            .OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, Underlying, expiry, 60_000m, "Call", 1m));
    }

    [Fact]
    public async Task Requests_reported_as_soon_as_the_desk_comes_back_make_it_forget_none_of_the_others()
    {
        var opened = await OpenRequestAsync();
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);

        for (var restart = 0; restart < Restarts; restart++)
        {
            var comingBack = desk.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(timeout.Token).AsTask();
            var reports = Enumerable.Range(0, RequestsReportedMeanwhile).Select(_ => desk.RecordAsync(opened with { RequestId = Guid.NewGuid() }));
            await Task.WhenAll([comingBack, .. reports]);

            (await ShowsAsync(desk, opened.RequestId, timeout.Token)).ShouldBeTrue();
        }
    }

    [Fact]
    public async Task A_halt_then_its_end_outlive_a_restart_of_the_desk()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        try
        {
            await desk.HaltQuotingAsync("venue outage", "alice");
            await RestartAsync(desk);

            var halted = await desk.DescribeDeskAsync();
            halted.IsHalted.ShouldBeTrue();
            halted.HaltedBy.ShouldBe("alice");
            (await desk.AdmitAsync($"client-{Guid.NewGuid():N}", 1m)).ShouldBe("DeskHalted");
        }
        finally
        {
            await desk.ResumeQuotingAsync("bob");
        }

        await RestartAsync(desk);
        var resumed = await desk.DescribeDeskAsync();
        resumed.IsHalted.ShouldBeFalse();
        var lifted = resumed.LiftedHalts.ShouldNotBeNull()[0];
        (lifted.HaltedBy, lifted.Reason, lifted.LiftedBy).ShouldBe(("alice", "venue outage", "bob"));
        lifted.LiftedAt.ShouldBeGreaterThan(lifted.HaltedAt);

        await desk.HaltQuotingAsync("second outage", "carol");
        await desk.ResumeQuotingAsync("dave");
        (await desk.DescribeDeskAsync()).LiftedHalts.ShouldNotBeNull().Take(2).Select(halt => (halt.HaltedBy, halt.Reason, halt.LiftedBy))
            .ShouldBe([("carol", "second outage", "dave"), ("alice", "venue outage", "bob")]);
    }

    [Fact]
    public async Task A_hedge_booked_before_a_restart_is_kept_and_never_booked_twice()
    {
        const string hedged = "HEDGEDBEFORERESTART";
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(hedged).QuoteVenueSpotAsync("binance", 100, TestClock.Current.GetUtcNow());
        var hedgeId = Guid.NewGuid();
        var booked = await desk.HedgeSliceAsync(hedgeId, hedged, "Buy", 3m, "alice");
        booked.IsExecuted.ShouldBeTrue();

        await RestartAsync(desk);

        (await desk.HedgeSliceAsync(hedgeId, hedged, "Buy", 3m, "alice")).Hedge.ShouldBe(booked.Hedge);
        var status = await desk.DescribeDeskAsync();
        status.Hedges.ShouldNotBeNull().Count(line => line.HedgeId == hedgeId).ShouldBe(1);
        status.Exposure.ShouldNotBeNull().Single(exposure => exposure.UnderlyingSymbol == hedged).DollarDelta.ShouldBe(300m);
    }

    [Fact]
    public async Task The_tiers_of_the_clients_outlive_a_restart_in_the_order_of_their_names()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var suffix = Guid.NewGuid().ToString("N");
        string[] clients = [$"zoe-{suffix}", $"ada-{suffix}"];
        try
        {
            foreach (var client in clients)
            {
                (await desk.SetClientTierAsync(client, "Gold", "alice")).ShouldBeNull();
            }

            await RestartAsync(desk);

            (await desk.DescribeAutoPricingRulesAsync()).ClientTiers.ShouldNotBeNull()
                .Where(line => clients.Contains(line.ClientId))
                .ShouldBe([new ClientTierLine(clients[1], "Gold"), new ClientTierLine(clients[0], "Gold")]);
        }
        finally
        {
            foreach (var client in clients)
            {
                await desk.SetClientTierAsync(client, null, "test");
            }
        }
    }

    private static async Task RestartAsync(IQuoteBlotterGrain desk) =>
        await desk.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);

    private static async Task<bool> ShowsAsync(IQuoteBlotterGrain desk, Guid requestId, CancellationToken cancellationToken)
    {
        await foreach (var views in desk.WatchAsync(cancellationToken))
        {
            if (views.Any(view => view.RequestId == requestId))
            {
                return true;
            }
        }

        return false;
    }
}
