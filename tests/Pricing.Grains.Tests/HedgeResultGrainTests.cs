using Orleans.Core.Internal;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class HedgeResultGrainTests(PricingClusterFixture fixture)
{
    private IQuoteBlotterGrain Desk => fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    private static DateTimeOffset Today => TestClock.Current.GetUtcNow().AddHours(-1);

    private async Task QuotedAsync(string underlyingSymbol, double price)
    {
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while ((await underlying.DescribeSpotHistoryAsync()).Spot is not { } spot || Math.Abs(spot - price) > 1e-9)
        {
            await underlying.QuoteVenueSpotAsync("kraken", price, TestClock.Current.GetUtcNow());
            await underlying.QuoteVenueSpotAsync("coinbase", price, TestClock.Current.GetUtcNow());
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private async Task<decimal?> ResultOfAsync(string underlyingSymbol, DateTimeOffset since) =>
        (await Desk.DescribeHedgeResultAsync(since)).ShouldNotBeNull().Single(line => line.UnderlyingSymbol == underlyingSymbol).Result;

    [Fact]
    public async Task A_hedge_earns_the_move_since_its_price_less_its_fees_and_keeps_it_across_a_restart_of_the_desk()
    {
        await fixture.FlattenTheDeskAsync();
        await QuotedAsync("EARNCOIN", 50_000);
        OrderBooksForTests.Shared.Show("EARNCOIN", new VenueOrderBook("Kraken", 0.001m, [new(49_990m, 5m)], [new(50_000m, 5m)]));
        (await Desk.HedgeAsync("EARNCOIN", "Buy", 2m, "alice")).IsExecuted.ShouldBeTrue();
        await QuotedAsync("EARNCOIN", 50_300);

        var before = await ResultOfAsync("EARNCOIN", Today);
        await Desk.Cast<IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        var after = await ResultOfAsync("EARNCOIN", Today);
        await fixture.FlattenTheDeskAsync();

        before.ShouldBe(500m);
        after.ShouldBe(500m);
        (await ResultOfAsync("EARNCOIN", Today)).ShouldBe(-100m);
    }

    [Fact]
    public async Task The_hedge_a_client_takes_with_its_options_counts_and_a_trade_given_up_leaves_nothing()
    {
        await fixture.FlattenTheDeskAsync();
        await QuotedAsync("GIVENCOIN", 100);
        DeskChainGreeks[] trade = [new("GIVENCOIN", DeskHedge.HeldWithoutExpiry, -300m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, -3m)])];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();
        await QuotedAsync("GIVENCOIN", 101);

        var held = await ResultOfAsync("GIVENCOIN", Today);
        await Desk.ReleaseExposureAsync(trade);
        var released = await ResultOfAsync("GIVENCOIN", Today);
        await fixture.FlattenTheDeskAsync();

        held.ShouldBe(-3m);
        released.ShouldBe(0m);
    }

    [Fact]
    public async Task A_hedge_held_before_the_first_price_known_is_not_measured()
    {
        await fixture.FlattenTheDeskAsync();
        DeskChainGreeks[] trade = [new("UNSEENCOIN", DeskHedge.HeldWithoutExpiry, 300m, 0m, [new DeskHeldUnits(HeldUnits.Underlying, 3m)])];
        (await Desk.ReserveExposureAsync(trade)).ShouldBeNull();

        var result = await ResultOfAsync("UNSEENCOIN", Today);
        await fixture.FlattenTheDeskAsync();

        result.ShouldBeNull();
    }
}
