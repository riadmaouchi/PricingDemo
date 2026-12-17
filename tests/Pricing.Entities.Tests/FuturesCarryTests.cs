namespace Pricing.Entities.Tests;

public sealed class FuturesCarryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private static VenueForwardQuote Forward(double price, double index = 60_000, bool isFutures = true) => new(price, index, isFutures, Now);

    [Fact]
    public void The_carry_of_one_venue_is_the_log_of_its_forward_over_its_index_per_year()
    {
        var carry = FuturesCarry.Of([Forward(60_000 * Math.Exp(0.05 * 0.25))], 0.25).ShouldNotBeNull();

        carry.Carry.ShouldBe(0.05, 1e-12);
        (carry.Venues, carry.FuturesPrices).ShouldBe((1, 1));
    }

    [Fact]
    public void Several_venues_give_their_median_carry_and_say_how_many_quote_a_real_future()
    {
        double PriceAt(double carry) => 60_000 * Math.Exp(carry * 0.5);

        var odd = FuturesCarry.Of([Forward(PriceAt(0.04)), Forward(PriceAt(0.10), isFutures: false), Forward(PriceAt(0.05))], 0.5).ShouldNotBeNull();
        var even = FuturesCarry.Of([Forward(PriceAt(0.04)), Forward(PriceAt(0.06))], 0.5).ShouldNotBeNull();

        odd.Carry.ShouldBe(0.05, 1e-12);
        (odd.Venues, odd.FuturesPrices).ShouldBe((3, 2));
        even.Carry.ShouldBe(0.05, 1e-12);
    }

    [Fact]
    public void Unusable_forwards_and_expiries_closer_than_a_day_give_no_carry()
    {
        FuturesCarry.Of([Forward(0), Forward(double.NaN), Forward(60_100, index: 0)], 0.5).ShouldBeNull();
        FuturesCarry.Of([], 0.5).ShouldBeNull();
        FuturesCarry.Of([Forward(60_010)], 0.5 / 365).ShouldBeNull();
        FuturesCarry.Of([Forward(60_010)], FuturesCarry.ShortestYearsToExpiry).ShouldNotBeNull();
        FuturesCarry.Of([Forward(60_010), Forward(0)], 0.5).ShouldNotBeNull().Venues.ShouldBe(1);
    }

    [Fact]
    public void A_carry_shorter_than_a_week_is_read_over_a_week_so_a_few_dollars_of_basis_stay_a_few_dollars()
    {
        var oneAndAHalfDays = 1.5 / 365;
        var forward = Forward(60_000 * Math.Exp(0.128 * oneAndAHalfDays));

        var carry = FuturesCarry.Of([forward], oneAndAHalfDays).ShouldNotBeNull().Carry;

        carry.ShouldBe(0.128 * 1.5 / 7, 1e-9);
        FuturesCarry.Of([forward], FuturesCarry.MaturityFloorInYears).ShouldNotBeNull().Carry.ShouldBe(0.128 * 1.5 / 7, 1e-9);
        FuturesCarry.Of([Forward(60_000 * Math.Exp(0.05 * 0.25))], 0.25).ShouldNotBeNull().Carry.ShouldBe(0.05, 1e-12);
    }

    [Fact]
    public void A_new_carry_moves_half_way_towards_its_value_each_minute()
    {
        var held = new FuturesCarry(0.04, 2, 2);
        var read = new FuturesCarry(0.08, 3, 1);

        read.SmoothedAfter(held, TimeSpan.FromMinutes(1)).ShouldBe(read with { Carry = 0.06 });
        read.SmoothedAfter(held, TimeSpan.FromMinutes(2)).Carry.ShouldBe(0.07, 1e-12);
        read.SmoothedAfter(held, TimeSpan.Zero).Carry.ShouldBe(0.04, 1e-12);
        read.SmoothedAfter(null, TimeSpan.FromMinutes(1)).ShouldBe(read);
        read.SmoothedAfter(held, TimeSpan.FromSeconds(-1)).ShouldBe(read);
        FuturesCarry.HalfLife.ShouldBe(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void The_carry_replaces_the_dividend_yield_so_the_rate_keeps_discounting()
    {
        var market = new FuturesCarry(0.03, 1, 1).Apply(new UnderlyingMarket(60_000, 0.5, 0.045, 0));

        market.RiskFreeRate.ShouldBe(0.045);
        market.DividendYield.ShouldBe(0.015, 1e-12);
    }

    [Fact]
    public void A_chain_keeps_the_newest_usable_forward_of_its_venue()
    {
        var chain = new VenueChainQuotes();

        chain.RecordForward(Forward(60_100)).ShouldBeTrue();
        chain.RecordForward(Forward(60_200) with { QuotedAt = Now.AddSeconds(-1) }).ShouldBeFalse();
        chain.RecordForward(Forward(60_200)).ShouldBeFalse();
        chain.RecordForward(Forward(0) with { QuotedAt = Now.AddSeconds(1) }).ShouldBeFalse();
        chain.RecordForward(null).ShouldBeFalse();
        chain.RecordForward(Forward(60_300) with { QuotedAt = Now.AddSeconds(1) }).ShouldBeTrue();

        chain.LatestForward.ShouldBe(Forward(60_300) with { QuotedAt = Now.AddSeconds(1) });
    }
}
