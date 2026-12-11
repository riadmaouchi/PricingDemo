namespace Quoting.Entities.Tests;

public sealed class StreamDecisionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 11, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, QuotedRight.Call);

    private static QuoteStream StreamFor(decimal quantity = 1m) =>
        new(Guid.NewGuid(), "client-1", ChristmasCall, quantity, Now, streamLifetime: TimeSpan.FromMinutes(2), quoteValidity: TimeSpan.FromSeconds(2));

    private static OptionPricingInputs Value(double theoreticalValue) => new(theoreticalValue, 5m, ScreenMarket.None);

    [Fact]
    public void The_trader_rejects_a_request_with_a_reason_and_the_client_can_no_longer_trade()
    {
        var stream = StreamFor();
        var quote = stream.Reprice(Value(3_601.3), Now)!.Value;

        var rejected = stream.Reject("  Size too large for this expiry  ", Now.AddSeconds(1), "trader-1");
        var hit = stream.Accept(quote.Version, ClientSide.Buy, Guid.NewGuid(), Now.AddSeconds(1.1));

        rejected.ShouldBeTrue();
        stream.Decisions[^1].ShouldBe(new StreamDecision(Now.AddSeconds(1), "trader-1", StreamDecisionKind.Rejected, "Size too large for this expiry"));
        stream.Status.ShouldBe(QuoteStreamStatus.Rejected);
        stream.RejectionReason.ShouldBe("Size too large for this expiry");
        stream.CurrentQuote.ShouldBeNull();
        stream.IsOpen.ShouldBeFalse();
        hit.Rejection.ShouldBe(AcceptanceRejection.NotStreaming);
    }

    [Fact]
    public void A_pulled_request_can_be_rejected_but_a_settled_one_cannot()
    {
        var pulled = StreamFor();
        pulled.Reprice(Value(3_601.3), Now);
        pulled.Pull(Now);
        var traded = StreamFor();
        var quote = traded.Reprice(Value(3_601.3), Now)!.Value;
        traded.Accept(quote.Version, ClientSide.Buy, Guid.NewGuid(), Now);

        pulled.Reject("Market too volatile", Now).ShouldBeTrue();
        traded.Reject("Too late", Now).ShouldBeFalse();
        traded.Status.ShouldBe(QuoteStreamStatus.Accepted);
        traded.RejectionReason.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_rejection_without_reason_is_refused(string reason) =>
        Should.Throw<ArgumentException>(() => StreamFor().Reject(reason, Now));

    [Fact]
    public void A_rejection_reason_longer_than_two_hundred_characters_is_refused()
    {
        Should.Throw<ArgumentException>(() => StreamFor().Reject(new string('x', 201), Now)).Message.ShouldStartWith("A rejection gives its reason in at most 200 characters.");
        StreamFor().Reject(new string('x', 200), Now).ShouldBeTrue();
    }

    [Fact]
    public void Every_decision_is_kept_with_its_author_its_time_and_its_detail()
    {
        var stream = StreamFor(quantity: 2m);
        stream.Reprice(Value(3_601.3), Now);
        stream.AdjustAutomaticPricing(new AutomaticPricing(2, -1), Now.AddSeconds(1), "trader-1");
        stream.PriceManually(null, 3_650m, Now.AddSeconds(2), "trader-1");
        stream.Pull(Now.AddSeconds(3), "trader-2");
        stream.Resume(Now.AddSeconds(4), "trader-2");
        var stale = stream.Accept(99, ClientSide.Buy, Guid.NewGuid(), Now.AddSeconds(5));
        var trade = stream.Accept(stream.CurrentQuote!.Value.Version, ClientSide.Buy, Guid.NewGuid(), Now.AddSeconds(6));

        stale.Rejection.ShouldBe(AcceptanceRejection.StaleQuote);
        trade.IsAccepted.ShouldBeTrue();
        stream.Decisions.ShouldBe(
        [
            new StreamDecision(Now, "client-1", StreamDecisionKind.Requested, "BTC 2026-12-25 62000 Call x 2"),
            new StreamDecision(Now.AddSeconds(1), "trader-1", StreamDecisionKind.AutomaticPricingAdjusted, "half spread 2 t, skew -1 t"),
            new StreamDecision(Now.AddSeconds(2), "trader-1", StreamDecisionKind.PricedManually, "bid - / ask 3650"),
            new StreamDecision(Now.AddSeconds(3), "trader-2", StreamDecisionKind.Pulled, ""),
            new StreamDecision(Now.AddSeconds(4), "trader-2", StreamDecisionKind.Resumed, ""),
            new StreamDecision(Now.AddSeconds(5), "client-1", StreamDecisionKind.HitRefused, "Buy v99: StaleQuote"),
            new StreamDecision(Now.AddSeconds(6), "client-1", StreamDecisionKind.Traded, "Buy 2 at 3650 (v4)"),
        ]);
    }

    [Fact]
    public void A_version_quoted_before_a_pull_is_never_reused_after_the_resume()
    {
        var stream = StreamFor();
        var beforePull = stream.Reprice(Value(3_601.3), Now)!.Value;
        stream.Pull(Now.AddSeconds(1));
        stream.Reprice(Value(3_651.3), Now.AddSeconds(1.2));

        var resumed = stream.Resume(Now.AddSeconds(1.5))!.Value;
        var lateHit = stream.Accept(beforePull.Version, ClientSide.Buy, beforePull.Ask, Guid.NewGuid(), Now.AddSeconds(1.6));

        resumed.Version.ShouldBeGreaterThan(beforePull.Version);
        lateHit.Rejection.ShouldBe(AcceptanceRejection.StaleQuote);
    }

    [Fact]
    public void Expiry_and_cancellation_are_recorded_once()
    {
        var expired = StreamFor();
        var cancelled = StreamFor();

        expired.ExpireIfOver(Now.AddMinutes(3));
        expired.ExpireIfOver(Now.AddMinutes(4));
        cancelled.Cancel(Now.AddSeconds(10));
        cancelled.Cancel(Now.AddSeconds(11));

        expired.Decisions.Select(decision => decision.Kind).ShouldBe([StreamDecisionKind.Requested, StreamDecisionKind.Expired]);
        expired.Decisions[^1].At.ShouldBe(expired.ExpiresAt);
        expired.Decisions[^1].DecidedBy.ShouldBe(QuoteStream.Desk);
        expired.Decisions[^1].Detail.ShouldBeEmpty();
        cancelled.Decisions[^1].Detail.ShouldBeEmpty();
        cancelled.Decisions.Select(decision => decision.Kind).ShouldBe([StreamDecisionKind.Requested, StreamDecisionKind.Cancelled]);
        cancelled.Decisions[^1].DecidedBy.ShouldBe("client-1");
    }

    [Fact]
    public void A_bid_only_manual_price_is_recorded_with_its_missing_ask()
    {
        var stream = StreamFor();
        stream.Reprice(new OptionPricingInputs(3_601.3, 5m, ScreenMarket.None), Now);

        stream.PriceManually(3_580m, null, Now, "trader-1");

        stream.Decisions[^1].Detail.ShouldBe("bid 3580 / ask -");
    }

    [Fact]
    public void A_manual_price_with_the_bid_on_the_ask_is_refused()
    {
        var stream = StreamFor();
        stream.Reprice(Value(3_600), Now);

        Should.Throw<ArgumentException>(() => stream.PriceManually(3_600m, 3_600m, Now)).Message.ShouldBe("A manual quote has positive prices and its bid below its ask.");
    }

    [Fact]
    public void Adjustments_on_a_settled_request_change_nothing_and_are_not_recorded()
    {
        var stream = StreamFor();
        stream.Cancel(Now);

        stream.AdjustAutomaticPricing(new AutomaticPricing(3, 0), Now, "trader-1").ShouldBeNull();
        stream.PriceManually(1m, 2m, Now, "trader-1").ShouldBeNull();
        stream.Pull(Now, "trader-1");

        stream.AutomaticPricing.ShouldBe(AutomaticPricing.Default);
        stream.Mode.ShouldBe(PricingMode.Automatic);
        stream.Decisions.Count.ShouldBe(2);
    }

    [Fact]
    public void A_long_negotiation_keeps_the_request_and_the_latest_ninety_nine_decisions()
    {
        var stream = StreamFor();
        for (var change = 0; change < 150; change++)
        {
            stream.AdjustAutomaticPricing(new AutomaticPricing(1 + (change % 5), 0), Now.AddMilliseconds(change), "trader-1");
        }

        stream.Decisions.Count.ShouldBe(100);
        stream.Decisions[0].Kind.ShouldBe(StreamDecisionKind.Requested);
        stream.Decisions[^1].At.ShouldBe(Now.AddMilliseconds(149));
        stream.Decisions[1].At.ShouldBe(Now.AddMilliseconds(51));
    }
}
