namespace Quoting.Entities.Tests;

public sealed class QuoteStreamSnapshotTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 22, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly QuotedOption Call60 = new(Guid.NewGuid(), "BTC", Christmas, 60_000m, QuotedRight.Call);
    private static readonly QuotedOption Call65 = new(Guid.NewGuid(), "BTC", Christmas, 65_000m, QuotedRight.Call);

    private static QuoteStream StreamOn(QuotedOption option) =>
        new(Guid.NewGuid(), "client-1", option, 2m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));

    [Fact]
    public void A_restored_stream_keeps_the_name_of_its_client_and_a_snapshot_written_before_names_reads_back_without_one()
    {
        var named = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 2m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2)) { ClientName = "Acme Capital" };

        QuoteStream.Restore(named.Snapshot(), TimeSpan.FromSeconds(2)).ClientName.ShouldBe("Acme Capital");
        QuoteStream.Restore(named.Snapshot() with { ClientName = null }, TimeSpan.FromSeconds(2)).ClientName.ShouldBeNull();
        StreamOn(Call60).ClientName.ShouldBeNull();
    }

    [Fact]
    public void A_restored_stream_keeps_the_size_of_its_contracts()
    {
        var index = new QuoteStream(Guid.NewGuid(), "client-1", Call60, 2m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2)) { ContractMultiplier = 100m };

        QuoteStream.Restore(index.Snapshot(), TimeSpan.FromSeconds(2)).ContractMultiplier.ShouldBe(100m);
        QuoteStream.Restore(StreamOn(Call60).Snapshot(), TimeSpan.FromSeconds(2)).ContractMultiplier.ShouldBe(1m);
    }

    [Fact]
    public void A_restored_stream_keeps_its_request_pricing_decisions_and_versions_but_no_executable_price()
    {
        var stream = StreamOn(Call60);
        stream.Reprice(new OptionPricingInputs(3_600, 5m, ScreenMarket.None), Now);
        stream.AdjustAutomaticPricing(new AutomaticPricing(3, 1), Now.AddSeconds(1), "trader");
        stream.PriceManually(3_500m, null, Now.AddSeconds(2), "trader");
        var versionBefore = stream.CurrentQuote!.Value.Version;

        var restored = QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2));

        restored.Snapshot().ShouldBeEquivalentTo(stream.Snapshot());
        restored.CurrentQuote.ShouldBeNull();
        restored.LastShownPrices.ShouldBe(new ShownPrices(3_500m, null, Now.AddSeconds(2)));
        (restored.Status, restored.Mode, restored.AutomaticPricing).ShouldBe((QuoteStreamStatus.Streaming, PricingMode.Manual, new AutomaticPricing(3, 1)));
        restored.Decisions.Select(decision => decision.Kind).ShouldBe([StreamDecisionKind.Requested, StreamDecisionKind.AutomaticPricingAdjusted, StreamDecisionKind.PricedManually]);
        restored.Reprice(new OptionPricingInputs(3_600, 5m, ScreenMarket.None), Now.AddSeconds(3))!.Value.Version.ShouldBeGreaterThan(versionBefore);
        restored.CurrentQuote!.Value.Bid.ShouldBe(3_500m);
    }

    [Fact]
    public void A_traded_strategy_is_restored_with_its_trade_and_the_fills_of_its_legs()
    {
        var stream = new QuoteStream(Guid.NewGuid(), "client-1", QuotedStrategy.Of("Call spread", [new StrategyLeg(Call60, 1, ClientSide.Buy), new StrategyLeg(Call65, 1, ClientSide.Sell)]), 3m, Now, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        var legValues = new Dictionary<Guid, OptionPricingInputs> { [Call60.OptionId] = new(3_600, 5m, ScreenMarket.None), [Call65.OptionId] = new(1_500, 5m, ScreenMarket.None) };
        var quote = stream.Reprice(legValues, Now)!.Value;
        stream.Accept(quote.Version, ClientSide.Buy, Guid.NewGuid(), Now);

        var restored = QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2));

        restored.Status.ShouldBe(QuoteStreamStatus.Accepted);
        restored.Trade.ShouldBe(stream.Trade);
        restored.LegFills.ShouldBe(stream.LegFills);
        (restored.Strategy.Name, restored.Strategy.Legs.Count).ShouldBe(("Call spread", 2));
        restored.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public void A_rejected_single_option_stream_is_restored_with_its_reason()
    {
        var stream = StreamOn(Call60);
        stream.Reject("too large", Now.AddSeconds(1), "trader");

        var restored = QuoteStream.Restore(stream.Snapshot(), TimeSpan.FromSeconds(2));

        (restored.Status, restored.RejectionReason, restored.Strategy.IsSingleOption, restored.Option).ShouldBe((QuoteStreamStatus.Rejected, "too large", true, Call60));
    }

    [Fact]
    public void A_restoration_is_recorded_as_a_desk_decision_saying_whether_the_request_quotes_again()
    {
        var open = QuoteStream.Restore(StreamOn(Call60).Snapshot(), TimeSpan.FromSeconds(2));
        var rejected = StreamOn(Call60);
        rejected.Reject("too large", Now, "trader");
        var settled = QuoteStream.Restore(rejected.Snapshot(), TimeSpan.FromSeconds(2));

        open.RecordRestoration(Now.AddMinutes(1));
        settled.RecordRestoration(Now.AddMinutes(1));

        open.Decisions[^1].ShouldBe(new StreamDecision(Now.AddMinutes(1), QuoteStream.Desk, StreamDecisionKind.Restored, "quoting again after an interruption"));
        settled.Decisions[^1].Detail.ShouldBe("read back after an interruption");
    }
}
