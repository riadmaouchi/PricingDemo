using Pricing.Contracts;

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
    }
}
