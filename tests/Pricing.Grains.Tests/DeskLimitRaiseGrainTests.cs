using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class DeskLimitRaiseGrainTests(PricingClusterFixture fixture)
{
    private readonly IQuoteBlotterGrain desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    private static DeskChainGreeks TradeWith(decimal dollarDelta) =>
        new("RAISEDDELTA", DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(40), dollarDelta, 0m);

    private Task RestartAsync() =>
        desk.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken).AsTask();

    private async Task<DeskLimitRaise> OpenRaiseAsync(string reason) =>
        (await desk.DescribeDeskAsync()).LimitRaises.ShouldNotBeNull().Single(raise => raise.Reason == reason);

    [Fact]
    public async Task A_trade_beyond_the_limit_passes_once_a_second_trader_approved_the_raise_even_after_a_restart_and_until_it_is_ended()
    {
        await fixture.FlattenTheDeskAsync();
        var reason = $"client block {Guid.NewGuid():N}";
        var usual = (await desk.DescribeDeskAsync()).MaximumNetDollarDeltaPerUnderlying;
        DeskChainGreeks[] trade = [TradeWith(usual * 1.4m)];
        (await desk.ReserveExposureAsync(trade)).ShouldBe("NetDeltaTooLarge");

        (await desk.AskLimitRaiseAsync("NetDollarDeltaPerUnderlying", usual * 1.5m, reason, "sub-alice", "alice")).ShouldBeNull();
        var asked = await OpenRaiseAsync(reason);
        (await desk.ApproveLimitRaiseAsync(asked.RaiseId, "sub-alice", "alice")).ShouldBe("SameTrader");
        (await desk.ReserveExposureAsync(trade)).ShouldBe("NetDeltaTooLarge");
        await RestartAsync();
        (await desk.ApproveLimitRaiseAsync(asked.RaiseId, "sub-bob", "bob")).ShouldBeNull();
        await RestartAsync();

        try
        {
            var raised = await desk.DescribeDeskAsync();
            raised.MaximumNetDollarDeltaPerUnderlying.ShouldBe(usual * 1.5m);
            var approved = await OpenRaiseAsync(reason);
            approved.ShouldBe(asked with { ApprovedById = "sub-bob", ApprovedBy = "bob", ApprovedAt = approved.ApprovedAt });
            approved.ApprovedAt.ShouldNotBeNull();
            (await desk.AcceptableExposureShareAsync(trade)).ShouldBe(1m);
            (await desk.ReserveExposureAsync(trade)).ShouldBeNull();
            await desk.ReleaseExposureAsync(trade);
        }
        finally
        {
            (await desk.EndLimitRaiseAsync(asked.RaiseId, "carol")).ShouldBeNull();
        }

        (await desk.DescribeDeskAsync()).MaximumNetDollarDeltaPerUnderlying.ShouldBe(usual);
        (await desk.ReserveExposureAsync(trade)).ShouldBe("NetDeltaTooLarge");
        (await desk.EndLimitRaiseAsync(asked.RaiseId, "carol")).ShouldBe("NoLongerAsked");
        var told = await PublishedTradesForTests.Shared.DecisionsOnceToldAsync(IQuoteBlotterGrain.Desk, decision => decision.Reason == reason, 3);
        told.Select(decision => (decision.Kind, decision.DecidedBy, decision.Before, decision.After)).ShouldBe(
        [
            ("LimitRaiseAsked", "alice", Limit(usual), $"{Limit(usual * 1.5m)} asked"),
            ("LimitRaiseApproved", "bob", Limit(usual), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Limit(usual * 1.5m)} until {asked.EndsAt:yyyy-MM-dd HH:mm} UTC, asked by alice")),
            ("LimitRaiseEnded", "carol", Limit(usual * 1.5m), Limit(usual)),
        ]);
    }

    private static string Limit(decimal amount) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"NetDollarDeltaPerUnderlying {amount:0.########}");

    [Fact]
    public async Task A_raise_that_is_declined_or_refused_leaves_the_limit_as_it_was()
    {
        var reason = $"declined {Guid.NewGuid():N}";
        var usual = (await desk.DescribeDeskAsync()).MaximumStressLoss;

        (await desk.AskLimitRaiseAsync("Unlimited", usual * 1.5m, reason, "sub-alice", "alice")).ShouldBe(IQuoteBlotterGrain.UnknownLimit);
        (await desk.AskLimitRaiseAsync("3", usual * 1.5m, reason, "sub-alice", "alice")).ShouldBe(IQuoteBlotterGrain.UnknownLimit);
        (await desk.AskLimitRaiseAsync("StressLoss", usual * 3m, reason, "sub-alice", "alice")).ShouldBe("TooHigh");
        (await desk.AskLimitRaiseAsync("StressLoss", usual * 1.5m, reason, "sub-alice", "alice")).ShouldBeNull();
        var asked = await OpenRaiseAsync(reason);
        (await desk.EndLimitRaiseAsync(asked.RaiseId, "bob")).ShouldBeNull();

        (await desk.ApproveLimitRaiseAsync(asked.RaiseId, "sub-bob", "bob")).ShouldBe("NoLongerAsked");
        (await desk.DescribeDeskAsync()).MaximumStressLoss.ShouldBe(usual);
        var told = await PublishedTradesForTests.Shared.DecisionsOnceToldAsync(IQuoteBlotterGrain.Desk, decision => decision.Reason == reason, 2);
        told.Select(decision => (decision.Kind, decision.DecidedBy)).ShouldBe([("LimitRaiseAsked", "alice"), ("LimitRaiseDeclined", "bob")]);
    }
}
