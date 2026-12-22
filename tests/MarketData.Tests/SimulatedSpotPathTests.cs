using MarketData.Entities;

namespace MarketData.Tests;

public sealed class SimulatedSpotPathTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    private static SimulatedSpotPath Bitcoin(int randomSeed = 42) => new(60_000, 0.55, SimulatedSpotPath.SeedOf(randomSeed, "BTC"), Interval);

    [Fact]
    public void Two_feeders_and_two_runs_read_the_same_price_at_the_same_instant()
    {
        var instant = Morning.AddMilliseconds(1_234);

        Bitcoin().PriceAt(instant).ShouldBe(Bitcoin().PriceAt(instant));
        Bitcoin().PriceAt(instant).ShouldBe(Bitcoin().PriceAt(Morning.AddMilliseconds(1_200)));
        Bitcoin().PriceAt(instant).ShouldNotBe(Bitcoin().PriceAt(Morning.AddMilliseconds(1_250)));
        Bitcoin(7).PriceAt(instant).ShouldNotBe(Bitcoin().PriceAt(instant));
    }

    [Fact]
    public void The_spot_of_an_instant_is_the_initial_price_moved_by_the_sum_of_the_last_four_hundred_seeded_shocks()
    {
        Bitcoin().PriceAt(Morning.AddMilliseconds(1_234)).ShouldBe(60_042.56708059484, 1e-6);
    }

    [Fact]
    public void A_quote_is_stamped_on_the_interval_it_falls_in()
    {
        Bitcoin().QuotedInstantOf(Morning.AddMilliseconds(1_234)).ShouldBe(Morning.AddMilliseconds(1_200));
        Bitcoin().QuotedInstantOf(Morning).ShouldBe(Morning);
        Bitcoin().QuotedInstantOf(new DateTimeOffset(2026, 12, 22, 10, 0, 0, 49, TimeSpan.FromHours(1))).Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void The_spot_wanders_around_its_initial_price_and_never_drifts_away_whatever_the_day()
    {
        var path = Bitcoin();
        var prices = Enumerable.Range(0, 20_000).Select(quote => path.PriceAt(Morning.AddYears(-1).AddMinutes(quote * 7))).ToArray();

        prices.ShouldAllBe(price => price > 60_000 * 0.97 && price < 60_000 * 1.03);
        prices.Average().ShouldBe(60_000, 60);
        prices.Max().ShouldBeGreaterThan(60_000 * 1.002);
        prices.Min().ShouldBeLessThan(60_000 * 0.998);
        prices.Count(price => Math.Abs(price - 60_000) >= 500).ShouldBeLessThan(prices.Length / 100);
    }

    [Fact]
    public void One_quote_moves_the_spot_by_a_small_step_so_the_chain_reads_as_a_market()
    {
        var path = Bitcoin();
        var steps = Enumerable.Range(0, 2_000)
            .Select(quote => Math.Abs(Math.Log(path.PriceAt(Morning.Add(Interval * (quote + 1))) / path.PriceAt(Morning.Add(Interval * quote)))))
            .ToArray();

        steps.Max().ShouldBeLessThan(0.002);
        steps.Count(step => step > 0).ShouldBe(steps.Length);
    }

    [Fact]
    public void Each_underlying_has_a_path_of_its_own()
    {
        SimulatedSpotPath.SeedOf(42, "BTC").ShouldBe(SimulatedSpotPath.SeedOf(42, "BTC"));
        SimulatedSpotPath.SeedOf(42, "BTC").ShouldNotBe(SimulatedSpotPath.SeedOf(42, "ETH"));
        SimulatedSpotPath.SeedOf(42, "BTC").ShouldNotBe(SimulatedSpotPath.SeedOf(43, "BTC"));
        SimulatedSpotPath.SeedOf(0, "").ShouldBe(0xCBF29CE484222325UL);
    }
}
