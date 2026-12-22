using Pricing.Contracts;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Grains.Tests;

public sealed class PricingContractsMappingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private static OptionMarketQuoteLine Quoted(OptionRightCode right, string venueSymbol) =>
        new(60_000, right, 2_990, 3_010, 0.5, 1.5, 2.5, Now, venueSymbol);

    [Fact]
    public void Parameters_held_for_one_expiry_reach_the_pricing_sheet_and_a_calibration_without_any_holds_nothing()
    {
        var calibrated = new UnderlyingPricingParametersUpdate(0.55, 0.04, 0, 3);
        var held = calibrated with { ExpiryHolds = [new ExpiryPricingHoldUpdate(new DateOnly(2026, 12, 25), 0.6, null, 0.01)] };

        calibrated.ToPricingParameters().ExpiryHolds.ShouldBeEmpty();
        held.ToPricingParameters().ExpiryHolds.ShouldBe([new ExpiryPricingHold(new DateOnly(2026, 12, 25), 0.6, null, 0.01)]);
    }

    [Fact]
    public void A_venue_put_stays_a_put_into_pricing_and_back_to_the_venue_quotes()
    {
        var quotes = new OptionChainMarketQuotes("deribit", Now, [Quoted(OptionRightCode.Call, "BTC-C"), Quoted(OptionRightCode.Put, "BTC-P")]);

        quotes.ToVenueOptionTicks().Select(tick => tick.Right).ShouldBe([OptionRight.Call, OptionRight.Put]);
        quotes.ToVenueQuotes().Select(quote => quote.Right).ShouldBe([OptionRight.Call, OptionRight.Put]);

        var chainQuotes = new VenueChainQuotes();
        chainQuotes.Merge(quotes.ToVenueOptionTicks());
        chainQuotes.ToMarketQuotes("deribit").Quotes.OrderBy(line => line.VenueSymbol, StringComparer.Ordinal).Select(line => line.Right)
            .ShouldBe([OptionRightCode.Call, OptionRightCode.Put]);
    }

    [Fact]
    public void A_revalued_chain_publishes_each_option_with_its_own_right_and_the_calibrated_volatility_without_a_smile()
    {
        var sheet = new OptionChainPricingSheet(
            new OptionChain(
                new OptionChainKey("BTC", new DateOnly(2026, 12, 25)),
                [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000), new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000)],
                OptionChain.DefaultExpiryCutoff),
            new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 3),
            TimeSpan.FromSeconds(5));
        sheet.QuoteSpot(new SpotQuote(61_000, Now));
        var values = sheet.Revalue(Now).ShouldNotBeNull();

        var update = sheet.ToUpdate(values);

        update.Values.Rights.ShouldBe([OptionRightCode.Call, OptionRightCode.Put]);
        update.ModelVolatility.ShouldBe(0.55);
    }
}
