namespace Quoting.Entities.Tests;

public sealed class PartialFillTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly DeskRiskLimits Limits = new(MaximumQuantity: 100m, MaximumPremiumPerTrade: 50_000m, MaximumOpenStreamsPerClient: 2, MaximumNotionalPerTrade: 1_000_000m, MaximumVegaPerVolatilityPointPerTrade: 1_000m);
    private static readonly DeskGreekLimits GreekLimits = new(1_000_000m, 10_000m, 10_000m);

    private static QuoteStream Priced(decimal quantity)
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", ChristmasCall, quantity, Now, streamLifetime: TimeSpan.FromMinutes(2), quoteValidity: TimeSpan.FromSeconds(2));
        stream.Reprice(new OptionPricingInputs(3_601.3, 5m, ScreenMarket.None, new PricingConditions(0.5, 6_000, 60_400, 60_000, 1, "Smile", "PutCallParity", MarketTheoreticalValue: 3_601.3, Delta: 0.5)), Now);
        return stream;
    }

    [Fact]
    public void A_trade_within_every_limit_is_acceptable_whole()
    {
        Limits.AcceptableShareOf(new TradeExposure(100m, 50_000m, 50_000m, 1_000_000m, 1_000m)).ShouldBe(1m);
    }

    [Fact]
    public void The_acceptable_share_of_a_trade_is_set_by_the_tightest_of_its_limits()
    {
        Limits.AcceptableShareOf(new TradeExposure(400m, 1_000m, 1_000m, 1_000m, 1m)).ShouldBe(0.25m);
        Limits.AcceptableShareOf(new TradeExposure(10m, 20_000m, 200_000m, 1_000m, 1m)).ShouldBe(0.25m);
        Limits.AcceptableShareOf(new TradeExposure(10m, 200_000m, 1_000m, 1_000m, 1m)).ShouldBe(0.25m);
        Limits.AcceptableShareOf(new TradeExposure(10m, 1_000m, 1_000m, 5_000_000m, 1m)).ShouldBe(0.2m);
        Limits.AcceptableShareOf(new TradeExposure(10m, 1_000m, 1_000m, 1_000m, 4_000m)).ShouldBe(0.25m);
        Limits.AcceptableShareOf(new TradeExposure(800m, 1_000m, 1_000m, 5_000_000m, 1m)).ShouldBe(0.125m);
    }

    [Fact]
    public void The_desk_may_take_a_growing_exposure_up_to_its_limit_and_any_trade_that_reduces_it()
    {
        var held = new DeskExposure([new ChainGreeks("BTC", Christmas, 600_000m, 2_000m)]);

        held.AcceptableShareOf([new ChainGreeks("BTC", Christmas, 800_000m, 0m)], GreekLimits).ShouldBe(0.5m);
        held.AcceptableShareOf([new ChainGreeks("BTC", Christmas, -800_000m, 0m)], GreekLimits).ShouldBe(1m);
        held.AcceptableShareOf([new ChainGreeks("BTC", Christmas, -3_200_000m, 0m)], GreekLimits).ShouldBe(0.5m);
        held.AcceptableShareOf([new ChainGreeks("ETH", Christmas, 2_000_000m, 0m)], GreekLimits).ShouldBe(0.5m);
        held.AcceptableShareOf([new ChainGreeks("BTC", Christmas, 0m, 16_000m)], GreekLimits).ShouldBe(0.5m);
        held.AcceptableShareOf([new ChainGreeks("BTC", Christmas, 0m, 0m)], GreekLimits).ShouldBe(1m);
    }

    [Fact]
    public void A_desk_already_beyond_its_limit_takes_nothing_more_but_still_what_brings_it_back()
    {
        var beyond = new DeskExposure([new ChainGreeks("BTC", Christmas, 1_500_000m, 0m)]);

        beyond.AcceptableShareOf([new ChainGreeks("BTC", Christmas, 100_000m, 0m)], GreekLimits).ShouldBe(0m);
        beyond.AcceptableShareOf([new ChainGreeks("BTC", Christmas, -6_000_000m, 0m)], GreekLimits).ShouldBe(0.5m);
    }

    [Theory]
    [InlineData("10", "0.25", "2")]
    [InlineData("10", "0.29", "2")]
    [InlineData("2.5", "0.5", "1.2")]
    [InlineData("2.55", "0.5", "1.27")]
    [InlineData("10", "1", null)]
    [InlineData("10", "0.05", null)]
    [InlineData("10", "0", null)]
    public void The_part_offered_is_the_share_of_the_request_rounded_down_to_its_own_precision_and_never_the_whole(string quantity, string share, string? part) =>
        Priced(decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture))
            .PartOf(decimal.Parse(share, System.Globalization.CultureInfo.InvariantCulture))
            .ShouldBe(part is null ? null : decimal.Parse(part, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void The_client_hits_a_part_of_the_request_at_the_price_shown_and_the_request_is_settled()
    {
        var stream = Priced(10m);
        var quote = stream.CurrentQuote!.Value;
        var tradeId = Guid.NewGuid();

        var acceptance = stream.Accept(quote.Version, ClientSide.Buy, quote.Ask, tradeId, Now.AddSeconds(1), 4m);

        acceptance.Trade.ShouldNotBeNull().Quantity.ShouldBe(4m);
        acceptance.Trade.Price.ShouldBe(quote.Ask!.Value);
        stream.LegFills.ShouldHaveSingleItem().Quantity.ShouldBe(4m);
        stream.Status.ShouldBe(QuoteStreamStatus.Accepted);
        stream.Decisions[^1].Detail.ShouldStartWith("Buy 4 at");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("11")]
    [InlineData("2.5")]
    public void A_quantity_the_request_does_not_offer_is_refused_and_the_request_keeps_streaming(string quantity)
    {
        var stream = Priced(10m);
        var quote = stream.CurrentQuote!.Value;

        stream.Accept(quote.Version, ClientSide.Buy, quote.Ask, Guid.NewGuid(), Now, decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture))
            .Rejection.ShouldBe(AcceptanceRejection.QuantityNotOffered);

        stream.Status.ShouldBe(QuoteStreamStatus.Streaming);
        stream.Offers(10m).ShouldBeTrue();
        stream.QuantityStep.ShouldBe(1m);
    }

    [Fact]
    public void The_exposure_and_the_desk_greeks_of_a_part_scale_with_its_quantity()
    {
        var stream = Priced(10m);

        var whole = stream.ExposureAt(100m);
        stream.ExposureAt(100m, 4m).ShouldBe(new TradeExposure(4m, 400m, whole.GrossPremium * 0.4m, whole.UnderlyingNotional * 0.4m, whole.VegaPerVolatilityPoint * 0.4m));
        stream.DeskGreeksOf(ClientSide.Buy, 5m).ShouldHaveSingleItem().DollarDelta.ShouldBe(stream.DeskGreeksOf(ClientSide.Buy).Single().DollarDelta / 2);
    }

    [Fact]
    public void A_request_counts_for_what_was_asked_until_it_trades_then_for_what_was_traded()
    {
        var stream = Priced(10m);
        var asked = (stream.QuantityTradedOrRequested, stream.DeskGreeksOf(ClientSide.Buy).Single().DollarDelta);

        stream.Accept(stream.CurrentQuote!.Value.Version, ClientSide.Buy, seenPrice: null, Guid.NewGuid(), Now, quantity: 4m).IsAccepted.ShouldBeTrue();

        asked.ShouldBe((10m, -300_000m));
        (stream.Quantity, stream.QuantityTradedOrRequested).ShouldBe((10m, 4m));
        stream.DeskGreeksOf(ClientSide.Buy).Single().DollarDelta.ShouldBe(asked.DollarDelta * 0.4m);
    }
}
