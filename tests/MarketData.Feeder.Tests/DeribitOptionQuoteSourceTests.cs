using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;

namespace MarketData.Feeder.Tests;

public sealed class DeribitOptionQuoteSourceTests
{
    private static readonly DateTimeOffset QuotedAt = new(2026, 11, 26, 16, 0, 0, TimeSpan.Zero);
    private static readonly HashSet<string> Followed = ["BTC", "SOL", "XRP"];

    [Theory]
    [InlineData("BTC-26MAR27-40000-C", "BTC", 2027, 3, 26, "40000", QuotedOptionRight.Call)]
    [InlineData("SOL_USDC-27NOV26-154-P", "SOL", 2026, 11, 27, "154", QuotedOptionRight.Put)]
    [InlineData("XRP_USDC-5DEC26-1d2-C", "XRP", 2026, 12, 5, "1.2", QuotedOptionRight.Call)]
    public void Reads_the_option_out_of_a_deribit_instrument_name(string name, string underlying, int year, int month, int day, string strike, QuotedOptionRight right)
    {
        DeribitOptionInstrument.TryParse(name, out var instrument).ShouldBeTrue();

        instrument.ShouldBe(new DeribitOptionInstrument(underlying, new DateOnly(year, month, day), decimal.Parse(strike, System.Globalization.CultureInfo.InvariantCulture), right));
    }

    [Theory]
    [InlineData("BTC-PERPETUAL")]
    [InlineData("BTC-26MAR27-40000-X")]
    [InlineData("BTC-31FEB27-40000-C")]
    public void Ignores_what_is_not_an_option(string name) => DeribitOptionInstrument.TryParse(name, out _).ShouldBeFalse();

    [Fact]
    public void Prices_inverse_options_in_dollars_with_the_index_and_keeps_linear_ones_as_they_are()
    {
        var updates = DeribitOptionQuoteSource.ToUpdates(
        [
            new DeribitOptionSummary("BTC-26MAR27-40000-C", "BTC", 0.3635m, 0.3665m, 0.36526873m, 61.86, 60_000m),
            new DeribitOptionSummary("SOL_USDC-26MAR27-112-P", "USDC", 42.85m, 44.81m, 43.79m, 76.61, 71.01m),
        ], Followed, QuotedAt);

        var bitcoinCall = updates.Single(update => update.UnderlyingSymbol == "BTC").Quote;
        bitcoinCall.BidPrice.ShouldBe(21_810m);
        bitcoinCall.AskPrice.ShouldBe(21_990m);
        bitcoinCall.MarkImpliedVolatility!.Value.ShouldBe(0.6186, 1e-12);
        var solanaPut = updates.Single(update => update.UnderlyingSymbol == "SOL").Quote;
        solanaPut.BidPrice.ShouldBe(42.85m);
        solanaPut.Right.ShouldBe(QuotedOptionRight.Put);
    }

    [Fact]
    public void Leaves_out_underlyings_nobody_follows_and_sides_nobody_quotes()
    {
        var updates = DeribitOptionQuoteSource.ToUpdates(
        [
            new DeribitOptionSummary("BTC-26MAR27-40000-P", "BTC", null, 0.01m, null, 61.86, 60_000m),
            new DeribitOptionSummary("ETH-27NOV26-3000-C", "ETH", 0.01m, 0.02m, null, 40.0, 3_000m),
        ], Followed, QuotedAt);

        updates.ShouldHaveSingleItem().Quote.BidPrice.ShouldBeNull();
        updates[0].ExpiryDate.ShouldBe(new DateOnly(2027, 3, 26));
    }
}
