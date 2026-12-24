using Pricing.Adapters.Catalogs;

namespace Pricing.Adapters.Tests;

public sealed class ListedProductExpiryScheduleTests
{
    private readonly ListedProductExpirySchedule schedule = new();

    [Theory]
    [InlineData("BTC")]
    [InlineData("eth")]
    [InlineData("SOL")]
    public void Crypto_options_expire_at_eight_utc_all_year(string underlyingSymbol)
    {
        schedule.ExpiresAt(underlyingSymbol, new DateOnly(2026, 12, 25)).ShouldBe(new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero));
        schedule.ExpiresAt(underlyingSymbol, new DateOnly(2027, 6, 25)).ShouldBe(new DateTimeOffset(2027, 6, 25, 8, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("SPX")]
    [InlineData(" spx ")]
    public void New_york_index_options_expire_at_the_close_which_moves_with_daylight_saving(string underlyingSymbol)
    {
        schedule.ExpiresAt(underlyingSymbol, new DateOnly(2027, 3, 12)).ShouldBe(new DateTimeOffset(2027, 3, 12, 21, 0, 0, TimeSpan.Zero));
        schedule.ExpiresAt(underlyingSymbol, new DateOnly(2027, 3, 19)).ShouldBe(new DateTimeOffset(2027, 3, 19, 20, 0, 0, TimeSpan.Zero));
    }
}
