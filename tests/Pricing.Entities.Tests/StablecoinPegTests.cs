namespace Pricing.Entities.Tests;

public sealed class StablecoinPegTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 17, 0, 0, TimeSpan.Zero);

    private static readonly SpotQuote OneDollar = new(1, DateTimeOffset.MaxValue);

    [Theory]
    [InlineData(1, PegStatus.Held)]
    [InlineData(1.0024, PegStatus.Held)]
    [InlineData(0.9976, PegStatus.Held)]
    [InlineData(1.0025, PegStatus.Held)]
    [InlineData(0.9975, PegStatus.Held)]
    [InlineData(1.0026, PegStatus.Strained)]
    [InlineData(0.9974, PegStatus.Strained)]
    [InlineData(0.9951, PegStatus.Strained)]
    [InlineData(1.005, PegStatus.Strained)]
    [InlineData(0.995, PegStatus.Strained)]
    [InlineData(0.9949, PegStatus.Lost)]
    [InlineData(1.0051, PegStatus.Lost)]
    [InlineData(0.88, PegStatus.Lost)]
    public void A_stablecoin_is_strained_beyond_a_quarter_of_a_percent_and_lost_beyond_half_a_percent(double price, PegStatus expected)
    {
        var peg = StablecoinPeg.Of("USDC", "USD", new SpotQuote(price, Now), OneDollar);

        peg.Status.ShouldBe(expected);
        peg.Deviation.ShouldNotBeNull().ShouldBe(price - 1, 1e-12);
        peg.QuotedAt.ShouldBe(Now);
    }

    [Fact]
    public void The_dollar_and_euro_stablecoins_are_followed_against_their_own_currency() =>
        StablecoinPeg.Followed.ShouldBe([("USDC", "USD"), ("USDT", "USD"), ("EURC", "EUR")]);

    [Fact]
    public void A_euro_stablecoin_is_measured_against_the_euro_and_dated_by_the_older_of_the_two_quotes()
    {
        var peg = StablecoinPeg.Of("EURC", "EUR", new SpotQuote(1.0664, Now), new SpotQuote(1.0664, Now.AddSeconds(-20)));

        (peg.PriceInReference, peg.Status, peg.QuotedAt).ShouldBe((1, PegStatus.Held, Now.AddSeconds(-20)));
    }

    [Fact]
    public void A_peg_without_both_prices_is_unknown_and_never_held()
    {
        var unknown = new StablecoinPeg("EURC", "EUR", null, null, PegStatus.Unknown);

        StablecoinPeg.Of("EURC", "EUR", null, OneDollar).ShouldBe(unknown);
        StablecoinPeg.Of("EURC", "EUR", new SpotQuote(1.06, Now), null).ShouldBe(unknown);
        StablecoinPeg.Of("EURC", "EUR", new SpotQuote(1.06, Now), new SpotQuote(0, Now)).ShouldBe(unknown);
        unknown.Deviation.ShouldBeNull();
    }

    [Fact]
    public void A_tether_that_lost_its_peg_is_the_one_whose_venues_are_set_aside() =>
        StablecoinPeg.LostDeviation.ShouldBe(StablecoinBasis.MaximumDepeg);
}
