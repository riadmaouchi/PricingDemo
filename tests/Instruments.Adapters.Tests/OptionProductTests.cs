using Instruments.Contracts.Products;

namespace Instruments.Adapters.Tests;

public sealed class OptionProductTests
{
    private static readonly OptionProduct Index = OptionProducts.Of("SPX");

    [Theory]
    [InlineData("2026-12-21T14:29:59Z", false)]
    [InlineData("2026-12-21T14:30:00Z", true)]
    [InlineData("2026-12-21T20:59:59Z", true)]
    [InlineData("2026-12-21T21:00:00Z", false)]
    [InlineData("2027-07-01T13:30:00Z", true)]
    [InlineData("2027-07-01T20:00:00Z", false)]
    [InlineData("2026-12-24T17:59:59Z", true)]
    [InlineData("2026-12-24T18:00:00Z", false)]
    [InlineData("2026-12-25T15:00:00Z", false)]
    [InlineData("2026-12-26T15:00:00Z", false)]
    public void An_index_trades_during_the_session_of_its_exchange_only(string instant, bool isOpen)
    {
        var at = DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture);

        Index.IsOpenAt(at).ShouldBe(isOpen);
        OptionProducts.Of("BTC").IsOpenAt(at).ShouldBeTrue();
    }

    [Fact]
    public void An_option_expiring_on_a_short_day_expires_at_the_early_close()
    {
        Index.ExpiresAt(new DateOnly(2026, 12, 24)).ShouldBe(new DateTimeOffset(2026, 12, 24, 18, 0, 0, TimeSpan.Zero));
        Index.ExpiresAt(new DateOnly(2026, 12, 31)).ShouldBe(new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void The_last_trading_day_up_to_a_date_skips_holidays_and_weekends_of_the_exchange_only()
    {
        Index.LastTradingDayUpTo(new DateOnly(2026, 12, 27)).ShouldBe(new DateOnly(2026, 12, 24));
        Index.LastTradingDayUpTo(new DateOnly(2027, 1, 8)).ShouldBe(new DateOnly(2027, 1, 8));
        OptionProducts.Of("BTC").LastTradingDayUpTo(new DateOnly(2026, 12, 27)).ShouldBe(new DateOnly(2026, 12, 27));
    }
}
