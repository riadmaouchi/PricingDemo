namespace Pricing.Entities.Tests;

public sealed class RecentTradedVolumeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    private static VenueTradedVolume Second(string venue, double secondsAgo, double volume = 1, double low = 100, double high = 102, double weighted = 101, int count = 2) =>
        new(venue, Now.AddSeconds(-secondsAgo), volume, low, high, weighted, count);

    [Fact]
    public void Seconds_come_back_oldest_first_from_the_instant_asked_and_by_venue_within_a_second()
    {
        var recent = new RecentTradedVolume(TimeSpan.FromMinutes(15));
        recent.Record(Second("coinbase", 2), Now).ShouldBeTrue();
        recent.Record(Second("binance", 2), Now).ShouldBeTrue();
        recent.Record(Second("binance", 5), Now).ShouldBeTrue();
        recent.Record(Second("binance", 10), Now).ShouldBeTrue();

        recent.Since(Now.AddSeconds(-5), Now).Select(second => (second.Venue, second.StartsAt)).ShouldBe(
        [
            ("binance", Now.AddSeconds(-5)),
            ("binance", Now.AddSeconds(-2)),
            ("coinbase", Now.AddSeconds(-2)),
        ]);
    }

    [Fact]
    public void The_same_second_from_both_feeders_of_a_pair_is_kept_once_with_the_larger_volume()
    {
        var recent = new RecentTradedVolume(TimeSpan.FromMinutes(15));

        recent.Record(Second("binance", 3, volume: 2), Now).ShouldBeTrue();
        recent.Record(Second("binance", 3, volume: 2), Now).ShouldBeFalse();
        recent.Record(Second("binance", 3, volume: 1.5), Now).ShouldBeFalse();
        recent.Record(Second("binance", 3, volume: 2.5), Now).ShouldBeTrue();

        recent.Since(Now.AddMinutes(-1), Now).ShouldHaveSingleItem().Volume.ShouldBe(2.5);
    }

    [Fact]
    public void Seconds_older_than_what_is_kept_are_refused_and_forgotten_and_one_from_the_future_is_refused()
    {
        var recent = new RecentTradedVolume(TimeSpan.FromMinutes(1));
        recent.Record(Second("binance", 50), Now).ShouldBeTrue();

        recent.Record(Second("binance", 61), Now).ShouldBeFalse();
        recent.Record(Second("binance", 60), Now).ShouldBeTrue();
        recent.Record(Second("binance", -1), Now).ShouldBeTrue();
        recent.Record(Second("binance", -2), Now).ShouldBeFalse();
        recent.Since(Now.AddHours(-1), Now).Select(second => second.StartsAt).ShouldBe([Now.AddSeconds(-60), Now.AddSeconds(-50), Now.AddSeconds(1)]);
        recent.Since(Now.AddHours(-1), Now.AddSeconds(15)).Select(second => second.StartsAt).ShouldBe([Now.AddSeconds(1)]);
    }

    [Theory]
    [InlineData("", 1, 100, 102, 101, 2)]
    [InlineData("binance", 0, 100, 102, 101, 2)]
    [InlineData("binance", double.NaN, 100, 102, 101, 2)]
    [InlineData("binance", 1, 0, 102, 101, 2)]
    [InlineData("binance", 1, 103, 102, 101, 2)]
    [InlineData("binance", 1, 100, double.PositiveInfinity, 101, 2)]
    [InlineData("binance", 1, 100, 102, 99, 2)]
    [InlineData("binance", 1, 100, 102, 103, 2)]
    [InlineData("binance", 1, 100, 102, 101, 0)]
    public void A_second_that_cannot_be_read_is_refused(string venue, double volume, double low, double high, double weighted, int count)
    {
        var recent = new RecentTradedVolume(TimeSpan.FromMinutes(15));

        recent.Record(new VenueTradedVolume(venue, Now, volume, low, high, weighted, count), Now).ShouldBeFalse();

        recent.Since(Now.AddMinutes(-1), Now).ShouldBeEmpty();
    }

    [Fact]
    public void A_second_traded_at_one_price_is_readable()
    {
        var recent = new RecentTradedVolume(TimeSpan.FromMinutes(15));

        recent.Record(Second("binance", 1, low: 100, high: 100, weighted: 100, count: 1), Now).ShouldBeTrue();
    }
}
