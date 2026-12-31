using Microsoft.Extensions.DependencyInjection;
using Orleans.TestingHost;
using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class QuoteStreamGrainTests(PricingClusterFixture fixture) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await fixture.FlattenTheDeskAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(15);

    private async Task<(IQuoteStreamGrain Stream, StreamRequest Request)> OpenOnQuotedChainAsync(string underlyingSymbol, decimal quantity = 10m)
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var request = new StreamRequest($"client-{Guid.NewGuid():N}", call.OptionId, underlyingSymbol, expiry, 60_000m, "Call", quantity);
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await stream.OpenAsync(request);
        return (stream, request);
    }

    private async Task<(IQuoteStreamGrain Stream, ListedOption Bought, ListedOption Sold)> OpenCallSpreadAsync(string underlyingSymbol)
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var ticks = new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false);
        var (bought, sold) = (new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, ticks), new ListedOption(Guid.NewGuid(), OptionRight.Call, 65_000, ticks));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [bought, sold], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await stream.OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", bought.OptionId, underlyingSymbol, expiry, 60_000m, "Call", 3m, "Call spread",
            [new StrategyLegRequest(bought.OptionId, 60_000m, "Call", 1, "Buy"), new StrategyLegRequest(sold.OptionId, 65_000m, "Call", 1, "Sell")]));
        return (stream, bought, sold);
    }

    private static async Task<QuoteStreamView> NextViewOnceReloadedAsync(IQuoteStreamGrain stream, Func<QuoteStreamView, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (true)
        {
            try
            {
                return await NextViewAsync(stream, isExpected);
            }
            catch (Exception reloading) when (reloading is IOException or TaskCanceledException && !timeout.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
            }
        }
    }

    private static async Task<QuoteStreamView> NextViewAsync(IQuoteStreamGrain stream, Func<QuoteStreamView, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        await foreach (var view in stream.WatchAsync(timeout.Token))
        {
            if (isExpected(view))
            {
                return view;
            }
        }

        throw new InvalidOperationException("The stream ended before the expected view.");
    }

    [Fact]
    public async Task The_desk_sees_the_name_the_client_signed_in_with_on_its_request()
    {
        var (_, request) = await OpenOnQuotedChainAsync("RFSNAME");
        var named = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());

        var view = await named.OpenAsync(request with { ClientName = "Acme Capital" });

        view.ClientName.ShouldBe("Acme Capital");
        (await named.DescribeAsync()).ClientName.ShouldBe("Acme Capital");
    }

    [Fact]
    public async Task A_blank_client_name_is_no_name()
    {
        var (_, request) = await OpenOnQuotedChainAsync("RFSBLANKNAME");

        var view = await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()).OpenAsync(request with { ClientName = "  " });

        view.ClientName.ShouldBeNull();
    }

    [Fact]
    public async Task Every_action_of_the_trader_is_in_the_view_as_soon_as_it_is_done()
    {
        var (stream, bought, sold) = await OpenCallSpreadAsync("RFSATONCE");
        var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });
        var fair = Math.Round((decimal)quoted.TheoreticalValue);
        LegQuoteLine[] legs = [new(bought.OptionId, fair + 1_000m, fair + 3_000m), new(sold.OptionId, 1_000m, 2_000m)];

        await ShowsAtOnceAsync("spread-trader", decidedBy => stream.AdjustAutomaticPricingAsync(2, 0, decidedBy));
        await ShowsAtOnceAsync("volatility-trader", decidedBy => stream.ShiftVolatilityAsync(1, decidedBy));
        await ShowsAtOnceAsync("manual-trader", decidedBy => stream.PriceManuallyAsync(fair - 500m, fair + 500m, decidedBy));
        await ShowsAtOnceAsync("leg-trader", decidedBy => stream.PriceByLegAsync(legs, decidedBy));
        (await stream.DescribeAsync() is { Mode: "Manual" } byLeg ? (byLeg.Bid, byLeg.Ask) : (null, null)).ShouldBe((fair - 1_000m, fair + 2_000m));
        await ShowsAtOnceAsync("handling-trader", decidedBy => stream.AssignAsync(decidedBy, decidedBy));
        (await stream.DescribeAsync()).HandledBy.ShouldBe("handling-trader");
        await ShowsAtOnceAsync("pulling-trader", stream.PullAsync);
        await ShowsAtOnceAsync("resuming-trader", stream.ResumeAsync);
        await ShowsAtOnceAsync("rejecting-trader", decidedBy => stream.RejectAsync("too large for today", decidedBy));

        async Task ShowsAtOnceAsync(string trader, Func<string, Task> act)
        {
            await act(trader);
            (await stream.DescribeAsync()).Decisions.ShouldContain(decision => decision.DecidedBy == trader);
        }
    }

    [Fact]
    public async Task A_view_is_delivered_once_to_whoever_watches_the_request()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSWATCHONCE");
        await NextViewAsync(stream, view => view.Ask is not null);
        await stream.PullAsync("alice");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        await using var watch = stream.WatchAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);
        (await watch.MoveNextAsync()).ShouldBeTrue();
        watch.Current.Status.ShouldBe("Pulled");

        var next = watch.MoveNextAsync();
        await stream.ResumeAsync("alice");

        (await next).ShouldBeTrue();
        watch.Current.Status.ShouldBe("Streaming");
    }

    [Fact]
    public async Task A_client_still_reading_a_price_when_its_trade_is_recorded_is_told_of_the_trade()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSLATEREADER");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        await using var watch = stream.WatchAsync(timeout.Token).GetAsyncEnumerator(timeout.Token);
        (await watch.MoveNextAsync()).ShouldBeTrue();

        (await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null)).IsAccepted.ShouldBeTrue();
        var lastStatus = watch.Current.Status;
        while (await watch.MoveNextAsync())
        {
            lastStatus = watch.Current.Status;
        }

        lastStatus.ShouldBe("Accepted");
    }

    [Fact]
    public async Task The_client_receives_an_executable_two_way_price_on_the_tick_grid_around_the_theoretical_value()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSQUOTE");

        var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });

        quoted.Status.ShouldBe("Streaming");
        quoted.TickSize.ShouldBe(5m);
        (quoted.Bid!.Value % 5m).ShouldBe(0m);
        (quoted.Ask!.Value % 5m).ShouldBe(0m);
        ((double)quoted.Bid.Value).ShouldBeLessThanOrEqualTo(quoted.TheoreticalValue);
        ((double)quoted.Ask.Value).ShouldBeGreaterThanOrEqualTo(quoted.TheoreticalValue);
        quoted.QuoteVersion.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_larger_request_on_the_same_option_is_quoted_wider()
    {
        var (smallStream, request) = await OpenOnQuotedChainAsync("RFSSIZE", quantity: 1m);
        var largeStream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await largeStream.OpenAsync(request with { Quantity = 16m });

        var small = await NextViewAsync(smallStream, view => view is { Bid: not null, Ask: not null });
        var large = await NextViewAsync(largeStream, view => view is { Bid: not null, Ask: not null });

        (small.SizeTicksOnBid, small.SizeTicksOnAsk).ShouldBe((0, 0));
        (large.SizeTicksOnBid, large.SizeTicksOnAsk).ShouldBe((4, 4));
        (large.Ask!.Value - large.Bid!.Value).ShouldBe(small.Ask!.Value - small.Bid!.Value + (8 * small.TickSize));
    }

    [Fact]
    public async Task Buying_a_call_spread_publishes_one_trade_per_leg_whose_prices_add_up_to_the_package_price()
    {
        var (stream, bought, sold) = await OpenCallSpreadAsync("RFSSPREAD");

        var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });
        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        quoted.StrategyName.ShouldBe("Call spread");
        quoted.Legs.Select(leg => (leg.Strike, leg.Direction)).ShouldBe([(60_000m, "Buy"), (65_000m, "Sell")]);
        outcome.IsAccepted.ShouldBeTrue();
        var legs = await PublishedLegsAsync(stream, expected: 2);
        legs.Select(leg => (leg.Trade.OptionId, leg.Trade.Side, leg.Trade.Quantity)).ShouldBe([(bought.OptionId, "Buy", 3m), (sold.OptionId, "Sell", 3m)]);
        (legs[0].Trade.Price - legs[1].Trade.Price).ShouldBe(outcome.Price!.Value);
        legs.Select(leg => leg.MessageId).Distinct().Count().ShouldBe(2);
        legs.ShouldAllBe(leg => leg.MessageId == leg.Trade.TradeId.ToString() && leg.Trade.RequestId == stream.GetPrimaryKey());
    }

    [Fact]
    public async Task Each_leg_of_a_trade_is_published_once_and_in_turn_while_the_broker_answers_slowly()
    {
        var (stream, bought, sold) = await OpenCallSpreadAsync("RFSSLOWBROKER");
        var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });
        PublishedTradesForTests.Shared.SlowDownFor(stream.GetPrimaryKey(), TimeSpan.FromMilliseconds(300));

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        outcome.IsAccepted.ShouldBeTrue();
        var legs = await PublishedLegsAsync(stream, expected: 2);
        legs.Select(leg => leg.Trade.OptionId).ShouldBe([bought.OptionId, sold.OptionId]);
        PublishedTradesForTests.Shared.MostConcurrentPublicationsFor(stream.GetPrimaryKey()).ShouldBe(1);
    }

    [Fact]
    public async Task A_client_is_answered_once_the_trade_is_journaled_while_the_broker_still_holds_its_publication()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSHELDBROKER");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        PublishedTradesForTests.Shared.HoldFor(stream.GetPrimaryKey());

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null).WaitAsync(UpdateTimeout, TestContext.Current.CancellationToken);

        outcome.IsAccepted.ShouldBeTrue();
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
        PublishedTradesForTests.Shared.ReleaseFor(stream.GetPrimaryKey());
        (await PublishedLegsAsync(stream, expected: 1)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_legs_of_a_trade_are_published_after_the_grain_lost_its_timers_without_anyone_calling_the_request_again()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSREMINDED");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        PublishedTradesForTests.Shared.MakeUnreachableFor(stream.GetPrimaryKey());

        (await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null)).IsAccepted.ShouldBeTrue();
        await stream.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
        PublishedTradesForTests.Shared.MakeReachableFor(stream.GetPrimaryKey());

        (await PublishedLegsAsync(stream, expected: 1)).ShouldHaveSingleItem().Trade.RequestId.ShouldBe(stream.GetPrimaryKey());
    }

    private async Task<bool> IsRemindedAsync(IQuoteStreamGrain stream)
    {
        var silo = fixture.Cluster.Primary.ShouldBeOfType<InProcessSiloHandle>();
        var reminders = await silo.SiloHost.Services.GetRequiredService<IReminderTable>().ReadRows(stream.GetGrainId());
        return reminders.Reminders.Any(reminder => reminder.ReminderName == QuoteStreamGrain.UnpublishedLegsReminder);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (!await condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    [Fact]
    public async Task A_trade_is_reminded_while_its_legs_wait_for_the_broker_and_no_longer_once_they_are_out()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSREMINDER");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        (await IsRemindedAsync(stream)).ShouldBeFalse();
        PublishedTradesForTests.Shared.MakeUnreachableFor(stream.GetPrimaryKey());

        (await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null)).IsAccepted.ShouldBeTrue();

        (await IsRemindedAsync(stream)).ShouldBeTrue();
        PublishedTradesForTests.Shared.MakeReachableFor(stream.GetPrimaryKey());
        await PublishedLegsAsync(stream, expected: 1);
        await WaitUntilAsync(async () => !await IsRemindedAsync(stream));
    }

    [Fact]
    public async Task A_reminder_of_another_name_or_arriving_once_every_leg_is_out_publishes_nothing()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSIDLEREMINDER");
        await NextViewAsync(stream, view => view.Ask is not null);
        var remindable = stream.AsReference<IRemindable>();

        await remindable.ReceiveReminder("another-reminder", default, TestContext.Current.CancellationToken);
        await remindable.ReceiveReminder(QuoteStreamGrain.UnpublishedLegsReminder, default, TestContext.Current.CancellationToken);

        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
        (await IsRemindedAsync(stream)).ShouldBeFalse();
    }

    private IReminderTable Reminders() =>
        fixture.Cluster.Primary.ShouldBeOfType<InProcessSiloHandle>().SiloHost.Services.GetRequiredService<IReminderTable>();

    private async Task PlantReminderAsync(IQuoteStreamGrain stream) =>
        await Reminders().UpsertRow(new ReminderEntry
        {
            GrainId = stream.GetGrainId(),
            ReminderName = QuoteStreamGrain.UnpublishedLegsReminder,
            StartAt = DateTime.UnixEpoch.AddYears(100),
            Period = TimeSpan.FromHours(1),
        });

    [Fact]
    public async Task A_reminder_left_behind_is_removed_when_it_arrives_with_nothing_to_publish_and_another_reminder_leaves_it()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSLEFTREMINDER");
        await NextViewAsync(stream, view => view.Ask is not null);
        await PlantReminderAsync(stream);
        var remindable = stream.AsReference<IRemindable>();

        await remindable.ReceiveReminder("another-reminder", default, TestContext.Current.CancellationToken);
        (await IsRemindedAsync(stream)).ShouldBeTrue();

        await remindable.ReceiveReminder(QuoteStreamGrain.UnpublishedLegsReminder, default, TestContext.Current.CancellationToken);
        (await IsRemindedAsync(stream)).ShouldBeFalse();
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_request_restored_with_legs_still_waiting_for_the_broker_is_reminded_again()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSRESTOREDREMINDER");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        PublishedTradesForTests.Shared.MakeUnreachableFor(stream.GetPrimaryKey());
        (await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null)).IsAccepted.ShouldBeTrue();
        var reminder = await Reminders().ReadRow(stream.GetGrainId(), QuoteStreamGrain.UnpublishedLegsReminder, TestContext.Current.CancellationToken);
        var etag = reminder.ShouldNotBeNull().ETag.ShouldNotBeNull();
        (await Reminders().RemoveRow(stream.GetGrainId(), QuoteStreamGrain.UnpublishedLegsReminder, etag, TestContext.Current.CancellationToken)).ShouldBeTrue();
        await stream.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);

        await stream.AsReference<IRemindable>().ReceiveReminder("another-reminder", default, TestContext.Current.CancellationToken);

        (await IsRemindedAsync(stream)).ShouldBeTrue();
        PublishedTradesForTests.Shared.MakeReachableFor(stream.GetPrimaryKey());
        await PublishedLegsAsync(stream, expected: 1);
        await WaitUntilAsync(async () => !await IsRemindedAsync(stream));
    }

    [Fact]
    public async Task A_request_arrives_priced_by_the_rules_of_its_underlying_and_size_and_says_so()
    {
        var (small, _) = await OpenOnQuotedChainAsync("RFSAUTORULES", quantity: 10m);
        var (large, _) = await OpenOnQuotedChainAsync("RFSAUTORULES", quantity: 60m);

        var smallView = await small.DescribeAsync();
        var largeView = await large.DescribeAsync();

        (smallView.HalfSpreadInTicks, smallView.SkewInTicks).ShouldBe((3, -1));
        (largeView.HalfSpreadInTicks, largeView.SkewInTicks).ShouldBe((5, 0));
        smallView.Decisions.ShouldContain(decision => decision.DecidedBy == RuledPricing.Author);
    }

    [Fact]
    public async Task The_trader_replaces_the_configured_rules_and_the_next_request_is_priced_by_them()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var configured = await desk.DescribeAutoPricingRulesAsync();
        configured.IsFromConfiguration.ShouldBeTrue();
        configured.Rules.ShouldContain(rule => rule.UnderlyingSymbol == "RFSAUTORULES" && rule.HalfSpreadInTicks == 3);
        try
        {
            (await desk.SetAutoPricingRulesAsync([new AutoPricingRuleLine("RFSSTOREDRULES", -1m, 2, 0)], "alice")).ShouldBe(IQuoteBlotterGrain.InvalidAutoPricingRules);
            (await desk.SetAutoPricingRulesAsync([.. configured.Rules, new AutoPricingRuleLine(" RFSSTOREDRULES ", 0m, 6, 2)], "alice")).ShouldBeNull();

            var stored = await desk.DescribeAutoPricingRulesAsync();
            (stored.IsFromConfiguration, stored.ChangedBy, stored.Rules.Last().UnderlyingSymbol).ShouldBe((false, "alice", "RFSSTOREDRULES"));
            stored.ChangedAt.ShouldNotBeNull();
            var (stream, _) = await OpenOnQuotedChainAsync("RFSSTOREDRULES");
            var view = await stream.DescribeAsync();
            (view.HalfSpreadInTicks, view.SkewInTicks).ShouldBe((6, 2));
        }
        finally
        {
            await desk.SetAutoPricingRulesAsync(configured.Rules, "test");
        }
    }

    [Fact]
    public async Task A_client_the_trader_placed_in_a_tier_is_priced_by_the_rule_of_its_tier()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var goldClient = $"client-{Guid.NewGuid():N}";
        try
        {
            (await desk.SetClientTierAsync(goldClient, " ", "alice")).ShouldBeNull();
            (await desk.SetClientTierAsync(goldClient, "Gold ", "alice")).ShouldBeNull();
            (await desk.SetClientTierAsync("", "Gold", "alice")).ShouldBe(IQuoteBlotterGrain.InvalidClientTier);
            (await desk.DescribeAutoPricingRulesAsync()).ClientTiers.ShouldNotBeNull().ShouldContain(new ClientTierLine(goldClient, "Gold"));

            var (other, request) = await OpenOnQuotedChainAsync("RFSTIER");
            var gold = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
            await gold.OpenAsync(request with { ClientId = goldClient });

            var otherView = await other.DescribeAsync();
            (otherView.HalfSpreadInTicks, otherView.SkewInTicks).ShouldNotBe((7, 1));
            var goldView = await gold.DescribeAsync();
            (goldView.HalfSpreadInTicks, goldView.SkewInTicks).ShouldBe((7, 1));
        }
        finally
        {
            await desk.SetClientTierAsync(goldClient, null, "test");
        }
    }

    [Fact]
    public async Task Every_new_quote_of_a_request_records_how_long_after_the_valuation_of_its_chain_it_came()
    {
        var delays = new System.Collections.Concurrent.ConcurrentQueue<(double Seconds, string? Underlying)>();
        using var listener = new System.Diagnostics.Metrics.MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == QuotingMetrics.MeterName && instrument.Name == "quoting.refresh_delay")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((_, seconds, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "underlying")
                {
                    delays.Enqueue((seconds, tag.Value as string));
                }
            }
        });
        listener.Start();

        var (stream, _) = await OpenOnQuotedChainAsync("RFSREFRESHDELAY");
        await NextViewAsync(stream, view => view.Ask is not null);

        await WaitUntilAsync(() => Task.FromResult(delays.Any(delay => delay.Underlying == "RFSREFRESHDELAY")));
        delays.Where(delay => delay.Underlying == "RFSREFRESHDELAY").ShouldAllBe(delay => delay.Seconds >= 0 && delay.Seconds < 30);
    }

    [Fact]
    public async Task A_rule_for_a_delta_band_prices_the_request_once_its_option_is_valued_and_never_over_the_trader()
    {
        var (ruled, _) = await OpenOnQuotedChainAsync("RFSDELTARULES");
        var opened = await ruled.DescribeAsync();
        opened.HalfSpreadInTicks.ShouldBeOneOf(2, 7);

        var valued = await NextViewAsync(ruled, view => view.HalfSpreadInTicks == 7);

        valued.SkewInTicks.ShouldBe(1);
        valued.Decisions.Count(decision => decision.DecidedBy == RuledPricing.Author).ShouldBe(2);

        var (adjusted, _) = await OpenOnQuotedChainAsync("RFSDELTATRADER");
        await adjusted.AdjustAutomaticPricingAsync(4, 0, "trader");
        var trader = await NextViewAsync(adjusted, view => view.Bid is not null && view.HalfSpreadInTicks == 4);
        trader.SkewInTicks.ShouldBe(0);
    }

    [Fact]
    public async Task A_rule_with_a_maximum_inventory_skew_leans_the_price_of_a_call_down_while_the_desk_is_long_delta()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var limit = (await desk.DescribeDeskAsync()).MaximumNetDollarDeltaPerUnderlying;
        var nextMonth = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(30);
        (await desk.ReserveExposureAsync([new DeskChainGreeks("RFSINVENTORY", nextMonth, limit, 0m)])).ShouldBeNull();
        var (leaning, _) = await OpenOnQuotedChainAsync("RFSINVENTORY");

        var leaned = await NextViewAsync(leaning, view => view.SkewInTicks == -4);

        leaned.HalfSpreadInTicks.ShouldBe(4);
        leaned.Decisions.ShouldContain(decision => decision.DecidedBy == RuledPricing.Author);
    }

    [Fact]
    public async Task A_request_for_nothing_a_side_that_is_neither_buy_nor_sell_and_a_stream_never_requested_are_refused()
    {
        var (stream, request) = await OpenOnQuotedChainAsync("RFSREFUSALS");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        var neverRequested = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());

        var forNothing = await Should.ThrowAsync<ArgumentOutOfRangeException>(() => fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()).OpenAsync(request with { Quantity = 0m }));
        forNothing.Message.ShouldContain("positive quantity");
        (await Should.ThrowAsync<ArgumentException>(() => stream.AcceptAsync(quoted.QuoteVersion, "Hold", null))).Message.ShouldContain("neither Buy nor Sell");
        (await Should.ThrowAsync<QuoteStreamUnavailableException>(() => neverRequested.DescribeAsync())).Message.ShouldContain(neverRequested.GetPrimaryKey().ToString());
    }

    public static TheoryData<string, Exception> OutagesOfTheStore => new()
    {
        { "UNREACHABLE", new IOException("The store is unreachable.") },
        { "CUT", new TaskCanceledException("The connection to the store was cut.") },
    };

    [Theory]
    [MemberData(nameof(OutagesOfTheStore), DisableDiscoveryEnumeration = true)]
    public async Task A_trade_the_journal_could_not_record_is_refused_and_never_published(string outage, Exception failure)
    {
        var underlyingSymbol = $"RFSJOURNAL{outage}";
        var (stream, _) = await OpenOnQuotedChainAsync(underlyingSymbol);
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        PricingSiloConfigurator.JournalSharedBySilos.MakeUnwritableFor(stream.GetPrimaryKey(), failure);

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);
        PricingSiloConfigurator.JournalSharedBySilos.MakeWritableFor(stream.GetPrimaryKey());

        (outcome.IsAccepted, outcome.Rejection, outcome.TradeId).ShouldBe((false, AcceptanceOutcome.Unconfirmed, null));
        var reloaded = await NextViewOnceReloadedAsync(stream, view => view.Decisions.Any(decision => decision.Kind == "Restored"));
        reloaded.Status.ShouldNotBe("Accepted");
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
        await UntilTheDeskHoldsAsync(underlyingSymbol, held => held == (0m, 0m));
    }

    [Theory]
    [MemberData(nameof(OutagesOfTheStore), DisableDiscoveryEnumeration = true)]
    public async Task A_decision_the_journal_could_not_record_fails_with_an_error_every_caller_can_read(string outage, Exception failure)
    {
        var (stream, _) = await OpenOnQuotedChainAsync($"RFSPULL{outage}");
        await NextViewAsync(stream, view => view.Ask is not null);
        PricingSiloConfigurator.JournalSharedBySilos.MakeUnwritableFor(stream.GetPrimaryKey(), failure);

        var unrecorded = await Should.ThrowAsync<IOException>(() => stream.PullAsync("trader-1"));
        PricingSiloConfigurator.JournalSharedBySilos.MakeWritableFor(stream.GetPrimaryKey());

        unrecorded.Message.ShouldContain("being reloaded from its journal");
    }

    [Fact]
    public async Task A_trade_whose_recording_got_no_answer_is_unconfirmed_then_booked_with_its_exposure()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSJOURNALMUTE");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        PricingSiloConfigurator.JournalSharedBySilos.LoseTheAnswerOfTheNextWriteOf(stream.GetPrimaryKey());

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        outcome.ShouldBe(new AcceptanceOutcome(false, AcceptanceOutcome.Unconfirmed, null, null));
        var reloaded = await NextViewOnceReloadedAsync(stream, view => view.Decisions.Any(decision => decision.Kind == "Restored"));
        (reloaded.Status, reloaded.TradePrice).ShouldBe(("Accepted", quoted.Ask));
        await UntilTheDeskHoldsAsync("RFSJOURNALMUTE", _ => PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).Count > 0);
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldHaveSingleItem().Trade.TradeId.ShouldBe(reloaded.TradeId.ShouldNotBeNull());
        (await HeldByTheDeskAsync("RFSJOURNALMUTE")).ShouldNotBe((0m, 0m));
    }

    [Fact]
    public async Task A_second_hit_in_progress_never_records_the_trade_the_journal_missed()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSJOURNALMISSED");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        var reminder = ReminderOutagesForTests.HoldTheNextOf(stream.GetGrainId());
        var secondHit = stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);
        await reminder.Started.WaitAsync(UpdateTimeout, TestContext.Current.CancellationToken);
        PricingSiloConfigurator.JournalSharedBySilos.FailTheNextWriteOf(stream.GetPrimaryKey());

        var missed = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);
        reminder.Release();

        missed.Rejection.ShouldBe(AcceptanceOutcome.Unconfirmed);
        (await secondHit).ShouldBe(new AcceptanceOutcome(false, AcceptanceOutcome.Unconfirmed, null, null));
        var reloaded = await NextViewOnceReloadedAsync(stream, view => view.Decisions.Any(decision => decision.Kind == "Restored"));
        reloaded.Status.ShouldNotBe("Accepted");
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
        await UntilTheDeskHoldsAsync("RFSJOURNALMISSED", held => held == (0m, 0m));
    }

    [Theory]
    [MemberData(nameof(OutagesOfTheStore), DisableDiscoveryEnumeration = true)]
    public async Task A_trade_nobody_could_be_reminded_of_is_refused_and_the_request_keeps_streaming(string outage, Exception failure)
    {
        var underlyingSymbol = $"RFSREMINDER{outage}";
        var (stream, _) = await OpenOnQuotedChainAsync(underlyingSymbol);
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        ReminderOutagesForTests.Refuse(stream.GetGrainId(), failure);

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        (outcome.IsAccepted, outcome.Rejection, outcome.TradeId).ShouldBe((false, QuoteStreamGrain.TradeNotRecorded, null));
        (await HeldByTheDeskAsync(underlyingSymbol)).ShouldBe((0m, 0m));
        (await stream.DescribeAsync()).Status.ShouldBe("Streaming");
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_trade_still_being_journaled_is_not_published_by_the_refresh_of_its_request()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSJOURNALSLOW");
        var (another, _) = await OpenOnQuotedChainAsync("RFSJOURNALMEANWHILE");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        var quotedMeanwhile = await NextViewAsync(another, view => view.Ask is not null);
        var writes = PricingSiloConfigurator.JournalSharedBySilos.HoldWritesOf(stream.GetPrimaryKey());

        var accepting = stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);
        await writes.Started.WaitAsync(UpdateTimeout, TestContext.Current.CancellationToken);
        PublishedTradesForTests.Shared.MakeUnreachableFor(another.GetPrimaryKey());
        (await another.AcceptAsync(quotedMeanwhile.QuoteVersion, "Buy", null)).IsAccepted.ShouldBeTrue();
        await RefreshedAsync(another, times: 5);

        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
        PublishedTradesForTests.Shared.MakeReachableFor(another.GetPrimaryKey());
        writes.Release();
        var outcome = await accepting;
        outcome.IsAccepted.ShouldBeTrue();
        (await PublishedLegsAsync(stream, expected: 1)).ShouldHaveSingleItem().Trade.TradeId.ShouldBe(outcome.TradeId!.Value);
    }

    private static async Task RefreshedAsync(IQuoteStreamGrain streamWithoutBroker, int times)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (PublishedTradesForTests.Shared.AttemptsFor(streamWithoutBroker.GetPrimaryKey()) < times)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    [Fact]
    public async Task A_calendar_spread_is_valued_from_both_chains_and_books_each_leg_on_its_own_expiry()
    {
        const string underlyingSymbol = "RFSCALENDAR";
        var (nearExpiry, farExpiry) = (DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30)), DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(60)));
        var ticks = new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false);
        var (near, far) = (new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, ticks), new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, ticks));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, nearExpiry), [near], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, farExpiry), [far], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await stream.OpenAsync(new StreamRequest($"client-{Guid.NewGuid():N}", near.OptionId, underlyingSymbol, nearExpiry, 60_000m, "Call", 2m, "Calendar",
            [new StrategyLegRequest(near.OptionId, 60_000m, "Call", 1, "Sell", nearExpiry), new StrategyLegRequest(far.OptionId, 60_000m, "Call", 1, "Buy", farExpiry)]));

        var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });
        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        quoted.TheoreticalValue.ShouldBeGreaterThan(0);
        quoted.Legs.Select(leg => leg.ExpiryDate).ShouldBe([nearExpiry, farExpiry]);
        outcome.IsAccepted.ShouldBeTrue();
        var legs = await PublishedLegsAsync(stream, expected: 2);
        legs.Select(leg => (leg.Trade.ExpiryDate, leg.Trade.Side)).ShouldBe([(nearExpiry, "Sell"), (farExpiry, "Buy")]);
        (legs[1].Trade.Price - legs[0].Trade.Price).ShouldBe(outcome.Price!.Value);
    }

    private static async Task<IReadOnlyList<(string MessageId, TradeExecuted Trade)>> PublishedLegsAsync(IQuoteStreamGrain stream, int expected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()) is var published && published.Count < expected)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }

        return PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey());
    }

    [Fact]
    public async Task A_trade_taking_the_net_vega_of_the_desk_beyond_its_limit_is_refused_and_one_reducing_it_is_accepted()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var heldBefore = (await desk.DescribeDeskAsync()).NetVegaPerVolatilityPoint;
        var inThreeMonths = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(90));
        var heldElsewhere = new[] { new DeskChainGreeks("RFSNETVEGAHELD", inThreeMonths, 0m, 125_000m), new DeskChainGreeks("RFSNETVEGAHELD", inThreeMonths.AddDays(30), 0m, 124_990m - heldBefore) };
        (await desk.ReserveExposureAsync(heldElsewhere)).ShouldBeNull();
        try
        {
            var (stream, _) = await OpenOnQuotedChainAsync("RFSNETVEGA");
            var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });

            var addingVega = await stream.AcceptAsync(quoted.QuoteVersion, "Sell", null);

            (addingVega.IsAccepted, addingVega.Rejection, addingVega.TradeId).ShouldBe((false, "NetVegaTooLarge", null));
            PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();

            var reducingVega = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

            reducingVega.IsAccepted.ShouldBeTrue();
            var status = await desk.DescribeDeskAsync();
            var traded = status.Exposure!.Single(underlying => underlying.UnderlyingSymbol == "RFSNETVEGA");
            traded.VegaPerVolatilityPoint.ShouldBeLessThan(0m);
            traded.DollarDelta.ShouldBeLessThan(0m);
            status.NetVegaPerVolatilityPoint.ShouldBeLessThan(249_990m);
            status.NetVegaPerVolatilityPoint.ShouldBe(249_990m + traded.VegaPerVolatilityPoint, 0.000001m);
        }
        finally
        {
            await desk.ReleaseExposureAsync(heldElsewhere);
        }
    }

    [Fact]
    public async Task A_trade_taking_the_vega_of_one_expiry_beyond_its_limit_is_refused_and_the_desk_names_that_expiry()
    {
        await fixture.FlattenTheDeskAsync();
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(90));
        DeskChainGreeks[] held = [new("EXPIRYVEGA", expiry, 0m, 149_000m), new("EXPIRYVEGA", expiry.AddDays(30), 0m, -100_000m)];
        (await desk.ReserveExposureAsync(held)).ShouldBeNull();
        try
        {
            (await desk.ReserveExposureAsync([new DeskChainGreeks("EXPIRYVEGA", expiry, 0m, 1_001m)])).ShouldBe("ExpiryVegaTooLarge");
            (await desk.AcceptableExposureShareAsync([new DeskChainGreeks("EXPIRYVEGA", expiry, 0m, 2_000m)])).ShouldBe(0.5m);

            var status = await desk.DescribeDeskAsync();
            status.LargestExpiryVega.ShouldBe(new DeskExpiryVega("EXPIRYVEGA", expiry, 149_000m));
            status.MaximumNetVegaPerExpiry.ShouldBe(150_000m);
        }
        finally
        {
            await desk.ReleaseExposureAsync(held);
        }
    }

    [Fact]
    public async Task A_trade_taking_the_worst_stress_loss_of_the_desk_beyond_its_limit_is_refused()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var limits = await desk.DescribeDeskAsync();
        limits.MaximumStressLoss.ShouldBe(5_000_000m);
        var losingInEveryMove = new double[StressGrid.Default.ListMoves().Count];
        Array.Fill(losingInEveryMove, -1d);
        var units = limits.MaximumStressLoss - 10m - limits.WorstStressLoss;
        var heldElsewhere = new[] { new DeskChainGreeks("RFSSTRESSHELD", DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(90)), 0m, 0m, [new DeskHeldUnits(Guid.NewGuid(), units, losingInEveryMove)]) };
        (await desk.ReserveExposureAsync(heldElsewhere)).ShouldBeNull();
        try
        {
            var (stream, _) = await OpenOnQuotedChainAsync("RFSSTRESS");
            var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });

            var refused = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

            (refused.IsAccepted, refused.Rejection, refused.TradeId).ShouldBe((false, "StressLossTooLarge", null));
            PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
        }
        finally
        {
            await desk.ReleaseExposureAsync(heldElsewhere);
        }

        (await desk.DescribeDeskAsync()).WorstStressLoss.ShouldBeLessThan(limits.MaximumStressLoss - 10m);
    }

    [Fact]
    public async Task A_trader_reads_the_risk_each_side_would_leave_before_giving_a_price_and_the_trade_leaves_that_risk()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var (stream, _) = await OpenOnQuotedChainAsync("RFSRISKAFTER");
        var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });

        var risk = (await stream.DescribeTradeRiskAsync()).ShouldNotBeNull();

        var (sold, bought) = (risk.IfClientBuys, risk.IfClientSells);
        (sold.Refusal, sold.IsEstimated, bought.Refusal, bought.IsEstimated).ShouldBe((null, false, null, false));
        sold.Before.ShouldBe(bought.Before);
        sold.After.ResultOfAMoveOnceHedged.ShouldBeLessThan(0m);
        bought.After.ResultOfAMoveOnceHedged.ShouldBeGreaterThan(0m);
        sold.After.WorstLoss.ShouldBeGreaterThan(bought.After.WorstLoss);

        (await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null)).IsAccepted.ShouldBeTrue();

        (await desk.DescribeDeskAsync()).WorstStressLoss.ShouldBe(sold.After.WorstLoss, sold.After.WorstLoss * 0.05m);
        (await stream.DescribeTradeRiskAsync()).ShouldBeNull();
    }

    [Theory]
    [InlineData(1.1, null)]
    [InlineData(0.93, "StressLossTooLarge")]
    public async Task A_trade_is_measured_by_the_engine_against_the_loss_left_to_the_desk(double shareOfTheLossLeft, string? rejection)
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var (stream, request) = await OpenOnQuotedChainAsync(rejection is null ? "RFSSTRESSROOM" : "RFSSTRESSSHORT");
        var quoted = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(request.UnderlyingSymbol, request.ExpiryDate));
        var revalued = (await chain.ValueUnderStressAsync([request.OptionId], QuoteStreamMapping.StressMoves)).ShouldHaveSingleItem();
        var lossOfTheTrade = request.Quantity * (decimal)(revalued.ValuesAfterEachMove.Max() - revalued.TheoreticalValue);
        var limits = await desk.DescribeDeskAsync();
        var losingInEveryMove = new double[StressGrid.Default.ListMoves().Count];
        Array.Fill(losingInEveryMove, -1d);
        var units = limits.MaximumStressLoss - limits.WorstStressLoss - (lossOfTheTrade * (decimal)shareOfTheLossLeft);
        DeskChainGreeks[] heldElsewhere = [new("RFSSTRESSLEFT", request.ExpiryDate, 0m, 0m, [new DeskHeldUnits(Guid.NewGuid(), units, losingInEveryMove)])];
        (await desk.ReserveExposureAsync(heldElsewhere)).ShouldBeNull();
        try
        {
            var answer = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

            (answer.IsAccepted, answer.Rejection).ShouldBe((rejection is null, rejection));
        }
        finally
        {
            await desk.ReleaseExposureAsync(heldElsewhere);
        }
    }

    [Fact]
    public async Task A_trader_hedges_the_desk_delta_on_the_simulated_venue_at_the_composite_spot()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>("HEDGECOIN");
        var now = TestClock.Current.GetUtcNow();
        await underlying.QuoteVenueSpotAsync("kraken", 50_000, now);
        await underlying.QuoteVenueSpotAsync("coinbase", 50_000, now);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (await underlying.DescribeCompositeSpotAsync() is null)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }

        var outcome = await desk.HedgeAsync("hedgecoin", "Sell", 2m, "alice");
        var hedge = outcome.Hedge.ShouldNotBeNull();
        try
        {
            outcome.IsExecuted.ShouldBeTrue();
            (hedge.UnderlyingSymbol, hedge.Side, hedge.Units, hedge.Price, hedge.Venue, hedge.DecidedBy).ShouldBe(("HEDGECOIN", "Sell", 2m, 50_000m, "simulated", "alice"));
            var status = await desk.DescribeDeskAsync();
            status.Exposure!.ShouldContain(new DeskUnderlyingExposure("HEDGECOIN", -100_000m, 0m));
            status.Hedges.ShouldNotBeNull().ShouldContain(hedge);
        }
        finally
        {
            await fixture.FlattenTheDeskAsync();
        }
    }

    [Fact]
    public async Task A_hedge_is_refused_for_no_units_or_without_a_venue_price_and_an_unknown_side_is_an_error()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

        (await desk.HedgeAsync("BTC", "Buy", 0m, "alice")).ShouldBe(new HedgeOutcome(false, "NothingToHedge", null));
        (await desk.HedgeAsync(" ", "Buy", 1m, "alice")).Refusal.ShouldBe("NothingToHedge");
        (await desk.HedgeAsync("NOSPOTCOIN", "Buy", 1m, "alice")).ShouldBe(new HedgeOutcome(false, "NoVenuePrice", null));
        await Should.ThrowAsync<ArgumentException>(() => desk.HedgeAsync("BTC", "Hold", 1m, "alice"));
    }

    [Fact]
    public async Task The_desk_keeps_its_exposure_across_a_reactivation_and_forgets_nothing_released()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(45));
        var trade = new[] { new DeskChainGreeks("RFSEXPOSUREKEPT", expiry, 12_000m, 30m) };

        (await desk.ReserveExposureAsync(trade)).ShouldBeNull();
        (await desk.DescribeDeskAsync()).Exposure!.ShouldContain(new DeskUnderlyingExposure("RFSEXPOSUREKEPT", 12_000m, 30m));

        await desk.ReleaseExposureAsync(trade);

        (await desk.DescribeDeskAsync()).Exposure!.ShouldNotContain(underlying => underlying.UnderlyingSymbol == "RFSEXPOSUREKEPT");
    }

    [Theory]
    [InlineData(10)]
    [InlineData((int)QuoteStream.MaximumVolatilityShift)]
    public async Task A_shifted_request_is_quoted_at_the_value_the_engine_computes_at_the_shifted_volatility(int points)
    {
        var underlyingSymbol = $"RFSEXACTSHIFT{points}";
        var (stream, request) = await OpenOnQuotedChainAsync(underlyingSymbol);
        await NextViewAsync(stream, view => view.Ask is not null);

        await stream.ShiftVolatilityAsync(points, "alice");
        var shifted = await NextViewAsync(stream, view => view.VolatilityShift == points && view.PricedWith is [_]);

        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(underlyingSymbol, request.ExpiryDate));
        var exact = (await chain.ValueWithVolatilityShiftAsync([request.OptionId], points)).ShouldHaveSingleItem().TheoreticalValue;
        var leg = shifted.PricedWith!.ShouldHaveSingleItem();
        leg.TheoreticalValue.ShouldBe(exact, 0.01);
        var atVolatilities = await chain.ValueAtVolatilitiesAsync([new OptionAtVolatility(Guid.NewGuid(), 0.5), new OptionAtVolatility(request.OptionId, 0.5), new OptionAtVolatility(request.OptionId, 0.9)]);
        atVolatilities[0].ShouldBeNull();
        atVolatilities[2]!.TheoreticalValue.ShouldBeGreaterThan(atVolatilities[1]!.TheoreticalValue);
        atVolatilities[1]!.Vega.ShouldBeGreaterThan(0);
        Math.Abs(leg.TheoreticalValue - (leg.MarketTheoreticalValue + (leg.Vega * points / 100))).ShouldBeGreaterThan(0.05);
    }

    [Fact]
    public async Task A_contract_of_a_hundred_units_reaches_the_premium_limit_a_hundred_times_sooner()
    {
        var (stream, _) = await OpenOnQuotedChainAsync(ContractMultipliersForTests.UnderlyingOfAHundredUnitsPerContract, quantity: 5m);
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        (outcome.IsAccepted, outcome.Rejection).ShouldBe((false, "PremiumTooLarge"));
    }

    [Fact]
    public async Task A_trade_whose_premium_exceeds_the_desk_limit_is_refused_and_nothing_is_published()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSPREMIUM", quantity: 500m);
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        (outcome.IsAccepted, outcome.Rejection, outcome.TradeId).ShouldBe((false, "PremiumTooLarge", null));
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
        (await stream.DescribeAsync()).Status.ShouldBe("Streaming");
        var acceptable = outcome.AcceptableQuantity.ShouldNotBeNull();
        acceptable.ShouldBeInRange(1m, 499m);
        acceptable.ShouldBeLessThanOrEqualTo(Math.Floor(1_000_000m / quoted.Ask!.Value));

        var part = await stream.AcceptPartAsync(quoted.QuoteVersion, "Buy", quoted.Ask, acceptable);

        (part.IsAccepted, part.Rejection, part.Price).ShouldBe((true, null, quoted.Ask));
        (await PublishedLegsAsync(stream, expected: 1)).ShouldHaveSingleItem().Trade.Quantity.ShouldBe(acceptable);
        (await stream.DescribeAsync()).Quantity.ShouldBe(acceptable);
        (await stream.AcceptPartAsync(quoted.QuoteVersion, "Buy", quoted.Ask, acceptable)).Rejection.ShouldBe("NotStreaming");
    }

    [Fact]
    public async Task A_quantity_the_request_does_not_offer_is_refused_before_any_check()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSPARTIAL", quantity: 3m);
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);

        (await stream.AcceptPartAsync(quoted.QuoteVersion, "Buy", quoted.Ask, 4m)).Rejection.ShouldBe("QuantityNotOffered");
        (await stream.AcceptPartAsync(quoted.QuoteVersion, "Buy", quoted.Ask, 0.5m)).Rejection.ShouldBe("QuantityNotOffered");
        (await stream.DescribeAsync()).Status.ShouldBe("Streaming");
    }

    [Fact]
    public async Task A_client_cannot_keep_more_open_streams_than_the_desk_allows()
    {
        var client = $"busy-client-{Guid.NewGuid():N}";
        var (first, request) = await OpenOnQuotedChainAsync("RFSBUSY");
        var opened = new List<IQuoteStreamGrain>();
        for (var index = 0; index < 3; index++)
        {
            var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
            await stream.OpenAsync(request with { ClientId = client });
            opened.Add(stream);
        }

        var refused = await Should.ThrowAsync<QuoteRequestRefusedException>(() => fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()).OpenAsync(request with { ClientId = client }));
        await opened[0].CancelAsync();
        await NextViewAsync(opened[0], view => view.Status == "Cancelled");
        var admittedAgain = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        await admittedAgain.OpenAsync(request with { ClientId = client });

        refused.Message.ShouldBe("TooManyOpenStreams");
        await Task.WhenAll([.. opened.Skip(1).Select(stream => stream.CancelAsync()), admittedAgain.CancelAsync(), first.CancelAsync()]);
    }

    [Fact]
    public async Task Halting_the_desk_pulls_every_open_price_and_refuses_new_requests_until_quoting_resumes()
    {
        var (stream, request) = await OpenOnQuotedChainAsync("RFSHALT");
        await NextViewAsync(stream, view => view.Ask is not null);
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        try
        {
            var pulled = await desk.HaltQuotingAsync("venue outage", "trader");

            pulled.ShouldBeGreaterThanOrEqualTo(1);
            (await NextViewAsync(stream, view => view.Status == "Pulled")).Bid.ShouldBeNull();
            var status = await desk.DescribeDeskAsync();
            (status.IsHalted, status.HaltedBy, status.Reason).ShouldBe((true, "trader", "venue outage"));
            (await Should.ThrowAsync<QuoteRequestRefusedException>(() => fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()).OpenAsync(request with { ClientId = "client-halted" })))
                .Message.ShouldBe("DeskHalted");
            (await desk.HaltQuotingAsync("again", "other")).ShouldBe(0);
        }
        finally
        {
            await desk.ResumeQuotingAsync("trader");
        }

        (await desk.DescribeDeskAsync()).IsHalted.ShouldBeFalse();
        await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()).OpenAsync(request with { ClientId = "client-resumed" });
    }

    [Fact]
    public async Task A_request_resumed_alone_while_the_desk_is_halted_is_pulled_again_and_cannot_be_traded()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSHALTRESUMED");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        try
        {
            await desk.HaltQuotingAsync("venue outage", "trader");
            await NextViewAsync(stream, view => view.Status == "Pulled");

            await stream.ResumeAsync("another-trader");
            var acceptance = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", quoted.Ask);

            acceptance.IsAccepted.ShouldBeFalse();
            acceptance.Rejection.ShouldBeOneOf("DeskHalted", "NotStreaming");
            (await NextViewAsync(stream, view => view.Status == "Pulled")).Ask.ShouldBeNull();
            (await desk.HaltQuotingAsync("again", "other")).ShouldBeGreaterThanOrEqualTo(0);
            (await desk.DescribeDeskAsync()).HaltedBy.ShouldBe("trader");
        }
        finally
        {
            await desk.ResumeQuotingAsync("trader");
        }
    }

    [Fact]
    public async Task A_request_declaring_other_terms_than_the_listed_option_is_rejected_before_any_price()
    {
        var (_, listed) = await OpenOnQuotedChainAsync("RFSTERMS");
        var mislabelled = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());

        await mislabelled.OpenAsync(listed with { ClientId = $"client-{Guid.NewGuid():N}", Right = "Put", Strike = 1m });

        var rejected = await NextViewAsync(mislabelled, view => view.Status == "Rejected");
        (rejected.Bid, rejected.Ask).ShouldBe((null, null));
        rejected.RejectionReason.ShouldBe("the option is listed as Call 60000");
    }

    private static async Task<QuoteStreamView> DescribedAsync(IQuoteStreamGrain stream, Func<QuoteStreamView, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (await stream.DescribeAsync() is var view && !isExpected(view))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }

        return await stream.DescribeAsync();
    }

    private static async Task<QuoteStreamView> RestoredAfterDeactivationAsync(IQuoteStreamGrain stream)
    {
        await stream.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        return await DescribedAsync(stream, view => view.Decisions.Any(decision => decision.Kind == "Restored"));
    }

    [Fact]
    public async Task A_request_comes_back_with_its_decisions_after_its_grain_was_deactivated()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSRESTORE");
        await DescribedAsync(stream, view => view.Ask is not null);
        await stream.AdjustAutomaticPricingAsync(3, 1, "alice");
        await stream.RejectAsync("too large for today", "alice");
        var before = await stream.DescribeAsync();

        var after = await RestoredAfterDeactivationAsync(stream);

        (after.Status, after.RejectionReason, after.HalfSpreadInTicks, after.SkewInTicks).ShouldBe(("Rejected", "too large for today", 3, 1));
        after.Decisions.Select(decision => (decision.Kind, decision.DecidedBy)).ShouldBe([.. before.Decisions.Select(decision => (decision.Kind, decision.DecidedBy)), ("Restored", "desk")]);
    }

    [Fact]
    public async Task An_open_request_goes_on_quoting_after_its_grain_was_deactivated()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSQUOTESON");
        await DescribedAsync(stream, view => view.Ask is not null);

        await RestoredAfterDeactivationAsync(stream);
        await DescribedAsync(stream, view => view.PricedWith is [_]);
        await stream.PriceManuallyAsync(null, 900_000m, "alice");
        await stream.AdjustAutomaticPricingAsync(4, 0, "alice");

        var quoted = await DescribedAsync(stream, view => view is { Mode: "Automatic", HalfSpreadInTicks: 4, Bid: not null, PricedWith: [_] });
        quoted.TheoreticalValue.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_trade_the_broker_could_not_take_is_published_once_when_its_request_comes_back()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSOUTBOX");
        var requestId = stream.GetPrimaryKey();
        var quoted = await DescribedAsync(stream, view => view.Ask is not null);
        PublishedTradesForTests.Shared.MakeUnreachableFor(requestId);

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);
        PublishedTradesForTests.Shared.Of(requestId).ShouldBeEmpty();
        PublishedTradesForTests.Shared.MakeReachableFor(requestId);
        (await RestoredAfterDeactivationAsync(stream)).Status.ShouldBe("Accepted");

        var published = await PublishedLegsAsync(stream, expected: 1);
        published.ShouldHaveSingleItem().MessageId.ShouldBe(outcome.TradeId.ToString());
        published[0].Trade.Price.ShouldBe(outcome.Price!.Value);
    }

    [Fact]
    public async Task The_desk_keeps_its_halt_and_the_requests_it_follows_after_its_grain_was_deactivated()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSDESK");
        var requestId = stream.GetPrimaryKey();
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        try
        {
            await desk.HaltQuotingAsync("night maintenance", "alice");

            await desk.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(UpdateTimeout);
            var followed = false;
            await foreach (var views in desk.WatchAsync(timeout.Token))
            {
                if (views.Any(view => view.RequestId == requestId))
                {
                    followed = true;
                    break;
                }
            }

            followed.ShouldBeTrue();
            var status = await desk.DescribeDeskAsync();
            (status.IsHalted, status.HaltedBy, status.Reason).ShouldBe((true, "alice", "night maintenance"));
        }
        finally
        {
            await desk.ResumeQuotingAsync("alice");
        }
    }

    [Fact]
    public async Task Accepting_the_current_quote_trades_once_and_publishes_the_trade_once()
    {
        var (stream, request) = await OpenOnQuotedChainAsync("RFSTRADE");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);
        var again = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        outcome.IsAccepted.ShouldBeTrue();
        again.Rejection.ShouldBe("NotStreaming");
        var published = PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldHaveSingleItem();
        published.MessageId.ShouldBe(outcome.TradeId.ToString());
        published.Trade.Price.ShouldBe(outcome.Price!.Value);
        published.Trade.Quantity.ShouldBe(request.Quantity);
        published.Trade.Side.ShouldBe("Buy");
        (await NextViewAsync(stream, view => view.Status == "Accepted")).TradePrice.ShouldBe(outcome.Price);
    }

    private async Task<(decimal DollarDelta, decimal Vega)> HeldByTheDeskAsync(string underlyingSymbol)
    {
        var status = await fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeDeskAsync();
        return status.Exposure?.SingleOrDefault(underlying => underlying.UnderlyingSymbol == underlyingSymbol) is { } held ? (held.DollarDelta, held.VegaPerVolatilityPoint) : (0m, 0m);
    }

    private async Task UntilTheDeskHoldsAsync(string underlyingSymbol, Func<(decimal DollarDelta, decimal Vega), bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (!isExpected(await HeldByTheDeskAsync(underlyingSymbol)))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    [Fact]
    public async Task A_version_the_desk_has_replaced_is_refused()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSSTALE");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion + 1_000, "Buy", null);

        (outcome.IsAccepted, outcome.Rejection, outcome.TradeId).ShouldBe((false, "StaleQuote", null));
        (await HeldByTheDeskAsync("RFSSTALE")).ShouldBe((0m, 0m));
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_trader_prices_manually_and_the_blotter_shows_it()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSMANUAL");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);
        var manualBid = Math.Floor((decimal)quoted.TheoreticalValue) - 1_000m;
        var manualAsk = Math.Ceiling((decimal)quoted.TheoreticalValue) + 1_000m;

        await stream.PriceManuallyAsync(manualBid, manualAsk, "trader-1");

        var manual = await NextViewAsync(stream, view => view.Mode == "Manual");
        (manual.Bid, manual.Ask).ShouldBe((manualBid, manualAsk));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        await foreach (var blotter in fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).WatchAsync(timeout.Token))
        {
            if (blotter.Any(view => view.RequestId == stream.GetPrimaryKey() && view.Mode == "Manual"))
            {
                return;
            }
        }
    }

    [Fact]
    public async Task A_pulled_stream_shows_no_price_until_the_trader_resumes_it()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSPULL");
        await NextViewAsync(stream, view => view.Ask is not null);

        await stream.PullAsync("trader-1");
        var pulled = await NextViewAsync(stream, view => view.Status == "Pulled");
        await stream.ResumeAsync("trader-1");
        var resumed = await NextViewAsync(stream, view => view is { Status: "Streaming", Ask: not null });

        (pulled.Bid, pulled.Ask).ShouldBe((null, null));
        resumed.Ask.ShouldNotBeNull();
    }

    [Fact]
    public void A_request_is_priced_on_the_desk_fair_and_keeps_the_market_value_beside_it()
    {
        var line = new OptionTheoreticalValueLine(Guid.NewGuid(), OptionRightCode.Call, 60_000, 3_000, 0.5, 0.0001, 70, -90, 30,
            2_990, 3_010, double.NaN, double.NaN, double.NaN, double.NaN, 5, 1, 1, 0.5, DeskFairValue: 3_120, DeskVolatility: 0.52);

        var inputs = QuoteStreamMapping.ToPricingInputs(line);
        var withoutMarks = QuoteStreamMapping.ToPricingInputs(line with { DeskFairValue = double.NaN, DeskVolatility = double.NaN });

        (inputs.TheoreticalValue, inputs.Conditions.ModelVolatility, inputs.Conditions.MarketTheoreticalValue).ShouldBe((3_120.0, 0.52, 3_000.0));
        (withoutMarks.TheoreticalValue, withoutMarks.Conditions.ModelVolatility).ShouldBe((3_000.0, 0.5));
    }

    [Fact]
    public async Task A_volatility_shift_moves_the_price_by_the_vega_and_every_quote_says_what_it_was_priced_with()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSVOLSHIFT");
        var market = await NextViewAsync(stream, view => view is { Ask: not null, PricedWith.Length: > 0 });
        var leg = market.PricedWith!.ShouldHaveSingleItem();
        leg.Vega.ShouldBeGreaterThan(0);
        leg.ParametersVersion.ShouldBeGreaterThan(0);
        leg.VolatilitySource.ShouldNotBeNull();

        await stream.ShiftVolatilityAsync(5, "alice");
        var shifted = await NextViewAsync(stream, view => view.VolatilityShift == 5 && view.PricedWith is [{ } pricedLeg] && pricedLeg.TheoreticalValue > leg.TheoreticalValue);

        var shiftedLeg = shifted.PricedWith!.ShouldHaveSingleItem();
        shiftedLeg.ModelVolatility.ShouldBe(leg.ModelVolatility + 0.05, 1e-9);
        shifted.Decisions.ShouldContain(decision => decision.Kind == "VolatilityShifted" && decision.DecidedBy == "alice");
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => stream.ShiftVolatilityAsync(25, "alice"));
    }

    [Fact]
    public async Task The_client_sees_every_pricing_decision_of_the_trader_and_trades_on_the_last_one()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSTRADER");
        var automatic = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });
        var spread = automatic.Ask!.Value - automatic.Bid!.Value;
        var tick = automatic.TickSize;

        await stream.AdjustAutomaticPricingAsync(halfSpreadInTicks: 3, skewInTicks: 0, "trader-1");
        var widened = await NextViewAsync(stream, view => view.HalfSpreadInTicks == 3 && view.SkewInTicks == 0);
        await stream.AdjustAutomaticPricingAsync(halfSpreadInTicks: 3, skewInTicks: 2, "trader-1");
        var skewed = await NextViewAsync(stream, view => view.SkewInTicks == 2);
        await stream.PriceManuallyAsync(null, 4_000m, "trader-1");
        var offerOnly = await NextViewAsync(stream, view => view.Mode == "Manual");
        var refusedSell = await stream.AcceptAsync(offerOnly.QuoteVersion, "Sell", null);
        await stream.AdjustAutomaticPricingAsync(halfSpreadInTicks: 1, skewInTicks: -1, "trader-1");
        var backToAutomatic = await NextViewAsync(stream, view => view is { Mode: "Automatic", SkewInTicks: -1, Bid: not null });
        var trade = await stream.AcceptAsync(backToAutomatic.QuoteVersion, "Sell", null);

        (widened.Ask!.Value - widened.Bid!.Value).ShouldBe(spread + (4 * tick));
        skewed.Bid.ShouldBe(widened.Bid + (2 * tick));
        skewed.Ask.ShouldBe(widened.Ask + (2 * tick));
        (offerOnly.Bid, offerOnly.Ask).ShouldBe((null, 4_000m));
        refusedSell.Rejection.ShouldBe("NoPriceOnThatSide");
        backToAutomatic.Bid.ShouldBe(automatic.Bid - tick);
        trade.Price.ShouldBe(backToAutomatic.Bid);
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldHaveSingleItem().Trade.Side.ShouldBe("Sell");
    }

    [Fact]
    public async Task A_pulled_stream_republishes_the_spread_the_trader_chose_meanwhile()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSPULLADJUST");
        var automatic = await NextViewAsync(stream, view => view is { Bid: not null, Ask: not null });

        await stream.PullAsync("trader-1");
        await NextViewAsync(stream, view => view.Status == "Pulled");
        await stream.AdjustAutomaticPricingAsync(halfSpreadInTicks: 2, skewInTicks: 0, "trader-1");
        var stillPulled = await stream.DescribeAsync();
        await stream.ResumeAsync("trader-1");
        var resumed = await NextViewAsync(stream, view => view is { Status: "Streaming", HalfSpreadInTicks: 2, Ask: not null });

        (stillPulled.Bid, stillPulled.Ask).ShouldBe((null, null));
        (resumed.Ask!.Value - resumed.Bid!.Value).ShouldBe(automatic.Ask!.Value - automatic.Bid!.Value + (2 * automatic.TickSize));
    }

    [Fact]
    public async Task A_skew_out_of_bounds_is_refused_readably()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSBOUNDS");

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => stream.AdjustAutomaticPricingAsync(1, 51, "trader-1"));
        await Should.ThrowAsync<ArgumentException>(() => stream.PriceManuallyAsync(4_000m, 3_000m, "trader-1"));
    }

    [Fact]
    public async Task The_trader_rejects_a_request_and_the_client_sees_why_and_who_decided()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSREJECT");
        var quoted = await NextViewAsync(stream, view => view.Ask is not null);

        await stream.RejectAsync("Size too large for this expiry", "trader-1");
        var rejected = await NextViewAsync(stream, view => view.Status == "Rejected");
        var hit = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        rejected.RejectionReason.ShouldBe("Size too large for this expiry");
        (rejected.Bid, rejected.Ask).ShouldBe((null, null));
        rejected.Decisions[0].Kind.ShouldBe("Requested");
        rejected.Decisions[^1].ShouldBe(rejected.Decisions[^1] with { DecidedBy = "trader-1", Kind = "Rejected", Detail = "Size too large for this expiry" });
        hit.Rejection.ShouldBe("NotStreaming");
        PublishedTradesForTests.Shared.Of(stream.GetPrimaryKey()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_client_coming_back_to_a_settled_request_still_sees_how_it_ended()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSCOMEBACK");
        await NextViewAsync(stream, view => view.Ask is not null);
        await stream.RejectAsync("Size too large", "trader-1");
        await NextViewAsync(stream, view => view.Status == "Rejected");
        var twentyRefreshesOfTheGrain = TimeSpan.FromSeconds(1);
        await Task.Delay(twentyRefreshesOfTheGrain, TestContext.Current.CancellationToken);

        var comeback = await NextViewAsync(stream, _ => true);

        comeback.Status.ShouldBe("Rejected");
        comeback.RejectionReason.ShouldBe("Size too large");
    }

    [Fact]
    public async Task A_rejection_without_reason_is_refused_readably()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSREJECTEMPTY");

        await Should.ThrowAsync<ArgumentException>(() => stream.RejectAsync("  ", "trader-1"));
    }

    [Fact]
    public async Task Opening_the_same_request_twice_keeps_a_single_stream()
    {
        var (stream, request) = await OpenOnQuotedChainAsync("RFSTWICE");
        var first = await NextViewAsync(stream, view => view.Ask is not null);

        var reopened = await stream.OpenAsync(request with { Quantity = 99m });

        reopened.Quantity.ShouldBe(first.Quantity);
        reopened.RequestId.ShouldBe(first.RequestId);
    }

    [Fact]
    public async Task A_quantity_outside_the_desk_limits_is_refused()
    {
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());
        var request = new StreamRequest($"client-{Guid.NewGuid():N}", Guid.NewGuid(), "RFSLIMIT", DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30)), 60_000m, "Call", 0m);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => stream.OpenAsync(request));
        (await Should.ThrowAsync<QuoteRequestRefusedException>(() => stream.OpenAsync(request with { Quantity = 1_000.01m }))).Message.ShouldBe("QuantityTooLarge");
    }

    [Fact]
    public async Task A_package_is_admitted_on_the_contracts_of_every_leg_not_on_its_quantity_alone()
    {
        const string underlyingSymbol = "RFSLIMITLEGS";
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var ticks = new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false);
        var (bought, sold) = (new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, ticks), new ListedOption(Guid.NewGuid(), OptionRight.Call, 65_000, ticks));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [bought, sold], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        StreamRequest RatioSpreadOf(decimal quantity) =>
            new($"client-{Guid.NewGuid():N}", bought.OptionId, underlyingSymbol, expiry, 60_000m, "Call", quantity, "Ratio spread",
                [new StrategyLegRequest(bought.OptionId, 60_000m, "Call", 1, "Buy"), new StrategyLegRequest(sold.OptionId, 65_000m, "Call", 2, "Sell")]);

        var refused = await Should.ThrowAsync<QuoteRequestRefusedException>(() => fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()).OpenAsync(RatioSpreadOf(334m)));
        var admitted = await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()).OpenAsync(RatioSpreadOf(333m));

        refused.Message.ShouldBe("QuantityTooLarge");
        admitted.Quantity.ShouldBe(333m);
    }

    [Fact]
    public async Task Watching_a_stream_nobody_requested_fails_readably()
    {
        var stream = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid());

        await Should.ThrowAsync<QuoteStreamUnavailableException>(() => stream.CancelAsync());
    }

    private static async Task<T> EventuallyAsync<T>(Func<T> read, Func<T, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (true)
        {
            if (read() is var value && isExpected(value))
            {
                return value;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    [Fact]
    public async Task A_traded_request_marks_its_trade_out_at_each_horizon_before_it_archives_its_history()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSMARKOUT");
        var quoted = await NextViewAsync(stream, view => view is { Ask: not null });
        var requestId = stream.GetPrimaryKey();

        var outcome = await stream.AcceptAsync(quoted.QuoteVersion, "Buy", null);

        outcome.IsAccepted.ShouldBeTrue();
        var archived = (await EventuallyAsync(() => PublishedTradesForTests.Shared.SettledOf(requestId), published => published.Count > 0)).ShouldHaveSingleItem();
        var markOuts = archived.Request.MarkOuts.ShouldNotBeNull();
        markOuts.Select(point => point.HorizonInMilliseconds).ShouldBe([100L, 200L, 300L]);
        markOuts.ShouldAllBe(point => point.DeskMarkOutPerPackage == quoted.Ask!.Value - point.PackageMid);
        markOuts.ShouldAllBe(point => point.ReadAt >= archived.Request.Decisions.Last(decision => decision.Kind == "Traded").DecidedAt);
    }

    [Fact]
    public async Task A_settled_request_archives_its_history_once_then_keeps_its_journal_only_for_the_retention()
    {
        var (stream, request) = await OpenOnQuotedChainAsync("RFSARCHIVE");
        await NextViewAsync(stream, view => view is { Bid: not null });
        var requestId = stream.GetPrimaryKey();

        await stream.CancelAsync();

        var archived = (await EventuallyAsync(() => PublishedTradesForTests.Shared.SettledOf(requestId), published => published.Count > 0)).ShouldHaveSingleItem();
        archived.MessageId.ShouldBe(requestId.ToString());
        archived.Request.Outcome.ShouldBe("Cancelled");
        archived.Request.ClientId.ShouldBe(request.ClientId);
        archived.Request.Legs.ShouldHaveSingleItem().OptionId.ShouldBe(request.OptionId);
        archived.Request.Decisions.Select(decision => decision.Kind).ShouldBe(["Requested", "Cancelled"], ignoreOrder: false);
        (await EventuallyAsync(() => JournalRetentionForTests.Shared.Of(stream.GetGrainId()), kept => kept.Count > 0)).ShouldAllBe(retention => retention == TimeSpan.FromDays(7));
        await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        PublishedTradesForTests.Shared.SettledOf(requestId).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_history_the_broker_refused_is_archived_once_the_broker_answers_again()
    {
        var (stream, _) = await OpenOnQuotedChainAsync("RFSARCHIVELATE");
        await NextViewAsync(stream, view => view is { Bid: not null });
        var requestId = stream.GetPrimaryKey();
        PublishedTradesForTests.Shared.MakeTheArchiveUnreachableFor(requestId);

        await stream.CancelAsync();
        await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        PublishedTradesForTests.Shared.SettledOf(requestId).ShouldBeEmpty();
        JournalRetentionForTests.Shared.Of(stream.GetGrainId()).ShouldBeEmpty();
        PublishedTradesForTests.Shared.MakeTheArchiveReachableFor(requestId);

        (await EventuallyAsync(() => PublishedTradesForTests.Shared.SettledOf(requestId), published => published.Count > 0)).ShouldHaveSingleItem();
    }
}
