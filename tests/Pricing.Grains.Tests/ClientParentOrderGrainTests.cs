using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class ClientParentOrderGrainTests(PricingClusterFixture fixture)
{
    private static readonly TimeSpan UpdateTimeout = TimeSpan.FromSeconds(20);

    private async Task<ParentOrderTerms> QuotedTermsAsync(string underlyingSymbol, decimal quantity, TimeSpan duration, decimal? limitPrice = null)
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var call = new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000, new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false));
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(underlyingSymbol, expiry), [call], OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(underlyingSymbol, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        await fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).QuoteVenueSpotAsync("binance", 60_000, TestClock.Current.GetUtcNow());
        var now = TestClock.Current.GetUtcNow();
        return new ParentOrderTerms($"client-{Guid.NewGuid():N}", call.OptionId, underlyingSymbol, expiry, 60_000m, "Call", "Buy", quantity, 1m, now, now.Add(duration), limitPrice);
    }

    private static async Task<ParentOrderView> EventuallyAsync(IClientParentOrderGrain order, Func<ParentOrderView, bool> isExpected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        var view = await order.DescribeAsync();
        while (!isExpected(view))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
            view = await order.DescribeAsync();
        }

        return view;
    }

    [Fact]
    public async Task A_parent_order_buys_its_quantity_as_children_hit_at_the_ask_each_booked_once()
    {
        var terms = await QuotedTermsAsync("PARENTCOIN", 2m, TimeSpan.FromSeconds(1));
        var order = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());

        (await order.StartAsync(terms)).State.ShouldBe("Working");
        var done = await EventuallyAsync(order, view => view.State == "Done");

        done.QuantityDone.ShouldBe(2m);
        done.Trades.Sum(trade => trade.Quantity).ShouldBe(2m);
        done.Trades.Select(trade => trade.RequestId).ShouldBeUnique();
        done.AveragePrice.ShouldNotBeNull().ShouldBeGreaterThan(0m);
        done.OpenChildRequest.ShouldBeNull();
        foreach (var trade in done.Trades)
        {
            var child = await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(trade.RequestId).DescribeAsync();
            (child.ClientId, child.Status, child.TradeSide, child.TradePrice).ShouldBe((terms.ClientId, "Accepted", "Buy", trade.Price));
        }

        (await order.StartAsync(terms with { Quantity = 5m })).Terms!.Quantity.ShouldBe(2m);
    }

    [Fact]
    public async Task A_child_priced_beyond_the_limit_is_never_hit_and_stopping_the_order_cancels_it()
    {
        var terms = await QuotedTermsAsync("LIMITEDPARENT", 1m, TimeSpan.FromMilliseconds(300), limitPrice: 0.01m);
        var order = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());
        await order.StartAsync(terms);

        var waiting = await EventuallyAsync(order, view => view.OpenChildRequest is not null);
        var child = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(waiting.OpenChildRequest!.Value);
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken))
        {
            timeout.CancelAfter(UpdateTimeout);
            while ((await child.DescribeAsync()).Ask is null)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
            }
        }

        (await child.DescribeAsync()).Ask.ShouldNotBeNull().ShouldBeGreaterThan(0.01m);
        (await order.DescribeAsync()).QuantityDone.ShouldBe(0m);

        var stopped = await order.StopAsync("trader");

        (stopped.State, stopped.QuantityDone, stopped.OpenChildRequest).ShouldBe(("Stopped", 0m, (Guid?)null));
        (await child.DescribeAsync()).Status.ShouldBe("Cancelled");
        (await order.ResumeAsync("trader")).State.ShouldBe("Stopped");
    }

    [Fact]
    public async Task The_trader_pauses_and_resumes_an_order_and_a_refused_order_keeps_its_reason()
    {
        var terms = await QuotedTermsAsync("PAUSEDPARENT", 3m, TimeSpan.FromMinutes(10));
        var order = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());
        await order.StartAsync(terms);

        (await order.PauseAsync("trader")).State.ShouldBe("Paused");
        (await order.ResumeAsync("trader")).State.ShouldBe("Working");

        var refused = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());
        var view = await refused.StartAsync(terms with { Quantity = 0m });
        (view.State, view.Refusal).ShouldBe(("Refused", "NothingToWork"));
        (await refused.PauseAsync("trader")).State.ShouldBe("Refused");
        await Should.ThrowAsync<ArgumentException>(() => fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid()).StartAsync(terms with { Side = "Hold" }));
    }

    private async Task<(IClientParentOrderGrain Order, Guid Child)> WaitingOnAChildAsync(string underlyingSymbol)
    {
        var terms = await QuotedTermsAsync(underlyingSymbol, 1m, TimeSpan.FromMilliseconds(300), limitPrice: 0.01m);
        var order = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());
        await order.StartAsync(terms);
        var waiting = await EventuallyAsync(order, view => view.OpenChildRequest is not null);
        return (order, waiting.OpenChildRequest!.Value);
    }

    [Fact]
    public async Task An_order_comes_back_after_its_grain_was_deactivated_with_the_child_it_had_open()
    {
        var (order, child) = await WaitingOnAChildAsync("RESTOREDPARENT");

        await order.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        var restored = await order.DescribeAsync();

        (restored.State, restored.OpenChildRequest).ShouldBe(("Working", (Guid?)child));
        (await order.StopAsync("trader")).State.ShouldBe("Stopped");
        (await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(child).DescribeAsync()).Status.ShouldBe("Cancelled");
    }

    [Fact]
    public async Task A_child_the_client_cancelled_is_closed_and_the_order_opens_another()
    {
        var (order, child) = await WaitingOnAChildAsync("CANCELLEDCHILD");

        await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(child).CancelAsync();
        var next = await EventuallyAsync(order, view => view.OpenChildRequest is { } open && open != child);

        next.QuantityDone.ShouldBe(0m);
        await order.StopAsync("trader");
    }

    private async Task<decimal> TakenByTheClientAsync(Guid request, string side)
    {
        var child = fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(request);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(UpdateTimeout);
        while (true)
        {
            var view = await child.DescribeAsync();
            if ((side == "Buy" ? view.Ask : view.Bid) is { } price && await child.AcceptAsync(view.QuoteVersion, side, price) is { IsAccepted: true, Price: { } paid })
            {
                return paid;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        }
    }

    [Fact]
    public async Task A_child_the_client_took_beyond_the_limit_counts_in_its_order()
    {
        await fixture.FlattenTheDeskAsync();
        var (order, child) = await WaitingOnAChildAsync("TAKENBEYONDTHELIMIT");

        var paid = await TakenByTheClientAsync(child, "Buy");
        var done = await EventuallyAsync(order, view => view.State == "Done");

        (done.QuantityDone, done.AveragePrice, done.Trades.ShouldHaveSingleItem().RequestId).ShouldBe((1m, paid, child));
    }

    [Fact]
    public async Task An_order_stopped_right_after_its_child_traded_keeps_the_trade()
    {
        await fixture.FlattenTheDeskAsync();
        var (order, child) = await WaitingOnAChildAsync("STOPPEDAFTERATRADE");

        await TakenByTheClientAsync(child, "Buy");
        var stopped = await order.StopAsync("trader");

        (stopped.QuantityDone, stopped.OpenChildRequest).ShouldBe((1m, (Guid?)null));
    }

    [Fact]
    public async Task A_child_the_client_took_the_other_way_never_counts_and_the_order_goes_on()
    {
        await fixture.FlattenTheDeskAsync();
        var (order, child) = await WaitingOnAChildAsync("TAKENTHEOTHERWAY");

        await TakenByTheClientAsync(child, "Sell");
        var next = await EventuallyAsync(order, view => view.OpenChildRequest is { } open && open != child);

        (next.State, next.QuantityDone).ShouldBe(("Working", 0m));
        await order.StopAsync("trader");
    }

    [Fact]
    public async Task A_selling_parent_order_hits_the_bid_and_comes_back_done_with_its_trades_once_reactivated()
    {
        var terms = await QuotedTermsAsync("SELLINGPARENT", 1m, TimeSpan.FromMilliseconds(300)) with { Side = "Sell" };
        var order = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());
        await order.StartAsync(terms);
        var done = await EventuallyAsync(order, view => view.State == "Done");

        await order.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);
        var restored = await order.DescribeAsync();

        var trade = done.Trades.ShouldHaveSingleItem();
        var child = await fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(trade.RequestId).DescribeAsync();
        (child.TradeSide, child.TradePrice).ShouldBe(("Sell", trade.Price));
        (restored.State, restored.QuantityDone, restored.Trades.Count, restored.OpenChildRequest).ShouldBe(("Done", 1m, 1, (Guid?)null));
    }

    [Fact]
    public async Task A_side_spelled_otherwise_than_the_contract_is_refused_with_its_reason()
    {
        var terms = await QuotedTermsAsync("SPELLEDPARENT", 1m, TimeSpan.FromMinutes(1));

        var refused = await Should.ThrowAsync<ArgumentException>(() => fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid()).StartAsync(terms with { Side = "buy" }));

        refused.Message.ShouldStartWith("Side buy is unknown.");
    }

    private static Task DeactivatedAsync(IClientParentOrderGrain order) =>
        order.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken).AsTask();

    [Fact]
    public async Task A_selling_order_reactivated_before_it_traded_keeps_its_side_and_limit_and_works_to_the_end()
    {
        var terms = await QuotedTermsAsync("REACTIVATEDSELLER", 1m, TimeSpan.FromMilliseconds(300), limitPrice: 0.01m) with { Side = "Sell" };
        var order = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());
        await order.StartAsync(terms);

        await DeactivatedAsync(order);

        (await EventuallyAsync(order, view => view.State == "Done")).QuantityDone.ShouldBe(1m);
    }

    [Fact]
    public async Task A_refused_or_stopped_order_stays_so_once_reactivated()
    {
        var terms = await QuotedTermsAsync("REACTIVATEDREFUSAL", 3m, TimeSpan.FromMinutes(10), limitPrice: 0.01m);
        var refused = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());
        var stopped = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(Guid.NewGuid());
        await refused.StartAsync(terms with { Quantity = 0m });
        await stopped.StartAsync(terms);
        await stopped.StopAsync("trader");

        await DeactivatedAsync(refused);
        await DeactivatedAsync(stopped);

        var refusedView = await refused.DescribeAsync();
        (refusedView.State, refusedView.Refusal, refusedView.Terms).ShouldBe(("Refused", "NothingToWork", terms with { Quantity = 0m }));
        (await stopped.DescribeAsync()).State.ShouldBe("Stopped");
    }

    [Fact]
    public async Task A_started_order_is_listed_by_the_desk_with_its_client_and_says_what_the_trader_may_do_now()
    {
        var terms = await QuotedTermsAsync("LISTEDPARENT", 2m, TimeSpan.FromHours(1), limitPrice: 1m);
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var orderId = Guid.NewGuid();
        var order = fixture.Cluster.GrainFactory.GetGrain<IClientParentOrderGrain>(orderId);

        var started = await order.StartAsync(terms);
        var paused = await order.PauseAsync("alice");
        var stopped = await order.StopAsync("alice");

        (await desk.DescribeParentOrdersAsync()).ShouldContain(new FollowedParentOrder(orderId, terms.ClientId));
        started.Actions.ShouldBe(["Pause", "Stop"]);
        paused.Actions.ShouldBe(["Resume", "Stop"]);
        stopped.Actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_desk_lists_its_latest_parent_orders_newest_first_each_once()
    {
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var orders = Enumerable.Range(0, Quoting.Grains.QuoteBlotterGrain.KeptParentOrders + 1).Select(index => new FollowedParentOrder(Guid.NewGuid(), $"client-{index}")).ToArray();

        foreach (var order in orders)
        {
            await desk.FollowParentOrderAsync(order);
        }

        await desk.FollowParentOrderAsync(orders[^1]);

        var listed = await desk.DescribeParentOrdersAsync();
        listed.Count.ShouldBe(Quoting.Grains.QuoteBlotterGrain.KeptParentOrders);
        listed[0].ShouldBe(orders[^1]);
        listed.ShouldNotContain(orders[0]);
        listed.Select(order => order.OrderId).Distinct().Count().ShouldBe(listed.Count);
    }
}
