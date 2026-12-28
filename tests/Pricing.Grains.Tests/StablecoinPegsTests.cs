using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class StablecoinPegsTests(PricingClusterFixture fixture)
{
    [Fact]
    public async Task The_desk_reads_each_stablecoin_against_its_own_currency_even_when_it_trades_every_other_minute()
    {
        var grains = fixture.Cluster.GrainFactory;
        var twoMinutesAgo = TestClock.Current.GetUtcNow().AddMinutes(-2);
        await grains.GetGrain<IUnderlyingGrain>("USDC").QuoteVenueSpotAsync("kraken", 0.996, twoMinutesAgo);
        await grains.GetGrain<IUnderlyingGrain>("EURC").QuoteVenueSpotAsync("kraken", 1.05, twoMinutesAgo);
        await grains.GetGrain<IUnderlyingGrain>("EUR").QuoteVenueSpotAsync("kraken", 1.05, twoMinutesAgo);

        var pegs = await grains.GetGrain<IStablecoinPegsGrain>(IStablecoinPegsGrain.Key).DescribePegsAsync();

        pegs.Select(peg => (peg.Token, peg.ReferenceCurrency, peg.Status)).ShouldBe([("USDC", "USD", "Strained"), ("USDT", "USD", "Unknown"), ("EURC", "EUR", "Held")]);
        pegs[0].Deviation.ShouldNotBeNull().ShouldBe(-0.004, 1e-12);
        pegs[2].PriceInReference.ShouldNotBeNull().ShouldBe(1, 1e-12);
        (await grains.GetGrain<IUnderlyingGrain>("USDC").DescribeCompositeSpotAsync()).ShouldBeNull();
        await AHedgeCountsABookInAStablecoinAtItsPriceInDollarsAsync();
    }

    [Theory]
    [InlineData("USDT", "USD", "Held", 0.999, 0.999)]
    [InlineData("USDT", "USD", "Strained", 0.996, 0.996)]
    [InlineData("USDT", "USD", "Lost", 0.98, null)]
    [InlineData("USDT", "USD", "Unknown", null, null)]
    [InlineData("USDT", "EUR", "Held", 1.0, null)]
    [InlineData("USDC", "USD", "Held", 1.0, null)]
    public void A_venue_is_set_aside_when_the_price_of_its_stablecoin_in_dollars_is_lost_or_unknown(string token, string reference, string status, double? price, double? expected) =>
        SimulatedHedgeVenue.DollarsPerTokenOf("USDT", [new StablecoinPegReading(token, reference, price, price - 1, null, status)]).ShouldBe((decimal?)expected);

    private async Task AHedgeCountsABookInAStablecoinAtItsPriceInDollarsAsync()
    {
        var grains = fixture.Cluster.GrainFactory;
        var underlying = grains.GetGrain<IUnderlyingGrain>("TETHERCOIN");
        var now = TestClock.Current.GetUtcNow();
        await underlying.QuoteVenueSpotAsync("kraken", 50_000, now);
        await underlying.QuoteVenueSpotAsync("coinbase", 50_000, now);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (await underlying.DescribeCompositeSpotAsync() is null)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }

        OrderBooksForTests.Shared.Show(
            "TETHERCOIN",
            new VenueOrderBook("Kraken", 0m, [new(49_990m, 9m)], [new(50_010m, 9m)]),
            new VenueOrderBook("Follows USDC", 0.001m, [new(50_000m, 1m)], [new(50_100m, 1m)], "USDC"),
            new VenueOrderBook("Follows USDT", 0m, [new(49_000m, 9m)], [new(49_100m, 9m)], "USDT"));

        var desk = grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var hedge = (await desk.HedgeAsync("TETHERCOIN", "Buy", 2m, "alice")).Hedge.ShouldNotBeNull();
        await desk.ReleaseExposureAsync([new DeskChainGreeks("TETHERCOIN", DateOnly.MaxValue, hedge.Units * hedge.Price, 0m)]);

        hedge.Shares.ShouldBe([new HedgeVenueShare("Follows USDC", 1m, 49_899.6m, 49.8996m), new HedgeVenueShare("Kraken", 1m, 50_010m, 0m)]);
    }
}
