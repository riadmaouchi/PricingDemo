namespace Quoting.Entities.Tests;

public sealed class MarketDataFreshnessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 14, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, QuotedRight.Call);
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(3);

    private static OptionPricingInputs ValuedAt(DateTimeOffset valuedAt, bool isSpotStale = false, bool isExpired = false) =>
        new(3_601.3, 5m, ScreenMarket.None, new PricingConditions(0.55, 120, 60_100, 60_000, 1, "Smile", "PutCallParity", ValuedAt: valuedAt, IsSpotStale: isSpotStale, IsExpired: isExpired));

    private static QuoteStream Stream() =>
        new(Guid.NewGuid(), "client-1", ChristmasCall, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2), Tolerance);

    [Fact]
    public void A_fresh_valuation_is_quoted()
    {
        var stream = Stream();

        stream.Reprice(ValuedAt(Now), Now.AddSeconds(1)).ShouldNotBeNull();
        stream.IsMarketFreshAt(Now.AddSeconds(1)).ShouldBeTrue();
    }

    [Fact]
    public void The_price_is_withdrawn_once_the_last_valuation_is_older_than_the_tolerance_and_never_extended()
    {
        var stream = Stream();
        var inputs = ValuedAt(Now);
        stream.Reprice(inputs, Now).ShouldNotBeNull();

        stream.Reprice(inputs, Now + Tolerance).ShouldNotBeNull();
        stream.Reprice(inputs, Now + Tolerance + TimeSpan.FromMilliseconds(1)).ShouldBeNull();

        stream.CurrentQuote.ShouldBeNull();
        stream.IsMarketFreshAt(Now + Tolerance + TimeSpan.FromMilliseconds(1)).ShouldBeFalse();
    }

    [Fact]
    public void A_package_is_fresh_only_while_every_leg_is()
    {
        var laterCall = ChristmasCall with { OptionId = Guid.NewGuid(), Strike = 65_000m };
        var spread = QuotedStrategy.Of("Call spread", [new StrategyLeg(ChristmasCall, 1, ClientSide.Buy), new StrategyLeg(laterCall, 1, ClientSide.Sell)]);
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", spread, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2), Tolerance);

        stream.Reprice(new Dictionary<Guid, OptionPricingInputs> { [ChristmasCall.OptionId] = ValuedAt(Now), [laterCall.OptionId] = ValuedAt(Now.AddSeconds(-10)) }, Now);

        stream.IsMarketFreshAt(Now).ShouldBeFalse();
        stream.CurrentQuote.ShouldBeNull();
    }

    [Fact]
    public void A_stale_spot_or_an_expired_chain_is_never_quoted()
    {
        var staleSpot = Stream();
        var expired = Stream();

        staleSpot.Reprice(ValuedAt(Now, isSpotStale: true), Now).ShouldBeNull();
        expired.Reprice(ValuedAt(Now, isExpired: true), Now).ShouldBeNull();

        (staleSpot.CurrentQuote, expired.CurrentQuote).ShouldBe((null, null));
    }

    [Fact]
    public void A_price_on_screen_cannot_be_hit_once_the_market_behind_it_went_stale()
    {
        var stream = Stream();
        var quote = stream.Reprice(ValuedAt(Now), Now).ShouldNotBeNull();

        var acceptance = stream.Accept(quote.Version, ClientSide.Buy, quote.Ask, Guid.NewGuid(), Now.AddSeconds(1) + Tolerance);

        acceptance.Rejection.ShouldBe(AcceptanceRejection.MarketDataStale);
        stream.Trade.ShouldBeNull();
        stream.CurrentQuote.ShouldBeNull();
    }

    [Fact]
    public void Quoting_resumes_as_soon_as_a_fresh_valuation_arrives()
    {
        var stream = Stream();
        stream.Reprice(ValuedAt(Now, isSpotStale: true), Now).ShouldBeNull();

        stream.Reprice(ValuedAt(Now.AddSeconds(3)), Now.AddSeconds(3)).ShouldNotBeNull();
    }

    [Fact]
    public void A_manual_price_is_withdrawn_too_when_the_market_goes_stale()
    {
        var stream = Stream();
        stream.Reprice(ValuedAt(Now), Now);
        stream.PriceManually(3_500m, 3_700m, Now, "desk-trader").ShouldNotBeNull();

        stream.Reprice(ValuedAt(Now), Now + Tolerance + TimeSpan.FromSeconds(1)).ShouldBeNull();

        stream.CurrentQuote.ShouldBeNull();
    }

    [Fact]
    public void Inputs_without_a_valuation_time_count_as_fresh()
    {
        new OptionPricingInputs(3_601.3, 5m, ScreenMarket.None).IsFreshAt(Now.AddDays(1), Tolerance).ShouldBeTrue();
        ValuedAt(Now).IsFreshAt(Now + Tolerance, Tolerance).ShouldBeTrue();
        ValuedAt(Now).IsFreshAt(Now + Tolerance + TimeSpan.FromTicks(1), Tolerance).ShouldBeFalse();
    }

    [Fact]
    public void A_restored_request_keeps_the_tolerance_of_the_desk()
    {
        var stream = Stream();
        stream.Reprice(ValuedAt(Now), Now);

        var restored = QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2), Tolerance);
        restored.Reprice(ValuedAt(Now), Now + Tolerance).ShouldNotBeNull();

        restored.Reprice(ValuedAt(Now), Now + Tolerance + TimeSpan.FromSeconds(1)).ShouldBeNull();
        restored.CurrentQuote.ShouldBeNull();
    }

    [Fact]
    public void Without_a_tolerance_of_its_own_a_request_waits_ten_seconds()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", ChristmasCall, 1m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        stream.Reprice(ValuedAt(Now), Now);

        QuoteStream.DefaultMarketDataTolerance.ShouldBe(TimeSpan.FromSeconds(10));
        stream.Reprice(ValuedAt(Now), Now.AddSeconds(9)).ShouldNotBeNull();
        stream.Reprice(ValuedAt(Now), Now.AddSeconds(11)).ShouldBeNull();
    }
}
