namespace Quoting.Entities.Tests;

public sealed class LastLookTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 22, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, QuotedRight.Call);

    private static OptionPricingInputs Value(double theoreticalValue) => new(theoreticalValue, 5m, ScreenMarket.None);

    private static QuoteStream Stream() =>
        new(Guid.NewGuid(), "client-1", ChristmasCall, 1m, Now, streamLifetime: TimeSpan.FromMinutes(2), quoteValidity: TimeSpan.FromSeconds(2), marketDataTolerance: TimeSpan.FromSeconds(7));

    [Fact]
    public void A_request_states_the_validity_of_its_quotes_and_the_age_of_market_data_it_accepts()
    {
        var stream = Stream();

        stream.QuoteValidity.ShouldBe(TimeSpan.FromSeconds(2));
        stream.MarketDataTolerance.ShouldBe(TimeSpan.FromSeconds(7));
    }

    [Fact]
    public void A_hit_on_the_current_version_is_kept_as_accepted_at_the_price_seen()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3), Now);

        stream.Accept(1, ClientSide.Buy, 3_605m, Guid.NewGuid(), Now.AddSeconds(1)).IsAccepted.ShouldBeTrue();

        var hit = stream.LastLookHits.ShouldHaveSingleItem();
        hit.ShouldBe(new LastLookHit(Now.AddSeconds(1), ClientSide.Buy, 1, 3_605m, 1, 3_605m, null));
        hit.Outcome.ShouldBe(LastLookOutcome.AcceptedAtThePriceSeen);
        hit.ImprovementForTheClient.ShouldBeNull();
    }

    [Fact]
    public void A_hit_on_a_replaced_version_served_at_a_better_ask_says_by_how_much_the_client_gained()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3), Now);
        stream.Reprice(Value(3_581.3), Now.AddMilliseconds(500));

        stream.Accept(1, ClientSide.Buy, 3_605m, Guid.NewGuid(), Now.AddSeconds(1)).IsAccepted.ShouldBeTrue();

        var hit = stream.LastLookHits.ShouldHaveSingleItem();
        (hit.ServedVersion, hit.ServedPrice).ShouldBe((2L, 3_585m));
        hit.Outcome.ShouldBe(LastLookOutcome.AcceptedAtABetterPrice);
        hit.ImprovementForTheClient.ShouldBe(20m);
    }

    [Fact]
    public void A_seller_served_at_a_higher_bid_gains_the_difference()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3), Now);
        stream.Reprice(Value(3_621.3), Now.AddMilliseconds(500));

        stream.Accept(1, ClientSide.Sell, 3_595m, Guid.NewGuid(), Now.AddSeconds(1)).IsAccepted.ShouldBeTrue();

        var hit = stream.LastLookHits.ShouldHaveSingleItem();
        hit.ServedPrice.ShouldBe(3_615m);
        hit.ImprovementForTheClient.ShouldBe(20m);
    }

    [Fact]
    public void A_hit_on_a_replaced_version_now_worse_for_the_client_is_kept_as_refused_with_the_current_price()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3), Now);
        stream.Reprice(Value(3_621.3), Now.AddMilliseconds(500));

        stream.Accept(1, ClientSide.Buy, 3_605m, Guid.NewGuid(), Now.AddSeconds(1)).Rejection.ShouldBe(AcceptanceRejection.StaleQuote);

        var hit = stream.LastLookHits.ShouldHaveSingleItem();
        hit.ShouldBe(new LastLookHit(Now.AddSeconds(1), ClientSide.Buy, 1, 3_605m, 2, 3_625m, AcceptanceRejection.StaleQuote));
        hit.Outcome.ShouldBe(LastLookOutcome.Refused);
        hit.ImprovementForTheClient.ShouldBeNull();
    }

    [Fact]
    public void A_hit_after_the_quote_expired_is_refused_and_a_hit_on_a_closed_request_leaves_no_trace()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3), Now);

        stream.Accept(1, ClientSide.Buy, 3_605m, Guid.NewGuid(), Now.AddSeconds(3)).Rejection.ShouldBe(AcceptanceRejection.QuoteExpired);
        stream.Cancel(Now.AddSeconds(4));
        stream.Accept(1, ClientSide.Buy, 3_605m, Guid.NewGuid(), Now.AddSeconds(5)).Rejection.ShouldBe(AcceptanceRejection.NotStreaming);

        stream.LastLookHits.ShouldHaveSingleItem().Refusal.ShouldBe(AcceptanceRejection.QuoteExpired);
    }

    [Fact]
    public void A_request_keeps_its_latest_hits_only_and_reads_them_back_after_a_restart()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3), Now);
        for (var hit = 0; hit < RequestDecisions.KeptLastLooks + 3; hit++)
        {
            stream.Accept(1, ClientSide.Buy, 3_605m, Guid.NewGuid(), Now.AddSeconds(3).AddMilliseconds(hit), quantity: 2m);
        }

        stream.LastLookHits.Count.ShouldBe(RequestDecisions.KeptLastLooks);
        stream.LastLookHits[0].At.ShouldBe(Now.AddSeconds(3).AddMilliseconds(3));
        stream.LastLookHits.ShouldAllBe(hit => hit.Refusal == AcceptanceRejection.QuantityNotOffered);

        var restored = QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2));

        restored.LastLookHits.ShouldBe(stream.LastLookHits);
    }
}
