using Gateway.OptionChainStreaming;

namespace Gateway.Tests;

public sealed class OptionChainFeedsReconnectionTests
{
    private static readonly OptionChainFeedsOptions Settings = new()
    {
        MinimumReconnectionDelay = TimeSpan.FromMilliseconds(100),
        MaximumReconnectionDelay = TimeSpan.FromSeconds(3),
    };

    [Theory]
    [InlineData(0, 0.0, 50)]
    [InlineData(0, 1.0, 100)]
    [InlineData(1, 1.0, 200)]
    [InlineData(3, 0.5, 600)]
    [InlineData(4, 1.0, 1_600)]
    [InlineData(5, 1.0, 3_000)]
    [InlineData(5, 0.0, 1_500)]
    [InlineData(40, 1.0, 3_000)]
    public void A_feed_waits_twice_as_long_after_each_failure_up_to_its_cap_less_a_random_half(int consecutiveFailures, double jitter, int milliseconds) =>
        Settings.ReconnectionDelayAfter(consecutiveFailures, jitter).ShouldBe(TimeSpan.FromMilliseconds(milliseconds));

    [Fact]
    public void Failures_beyond_ten_double_the_delay_no_more()
    {
        var uncapped = new OptionChainFeedsOptions { MinimumReconnectionDelay = TimeSpan.FromMilliseconds(1), MaximumReconnectionDelay = TimeSpan.FromHours(1) };

        uncapped.ReconnectionDelayAfter(30, 1.0).ShouldBe(TimeSpan.FromMilliseconds(1_024));
    }
}
