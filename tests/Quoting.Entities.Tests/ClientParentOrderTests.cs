namespace Quoting.Entities.Tests;

public sealed class ClientParentOrderTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption Call = new(Guid.NewGuid(), "BTC", new DateOnly(2027, 3, 26), 100_000m, QuotedRight.Call);

    private static readonly Guid OrderId = Guid.NewGuid();

    private static ClientParentOrder TenOverTenMinutes(decimal? limit = null, ClientSide side = ClientSide.Buy) =>
        ClientParentOrder.Work(OrderId, "client-a", Call, side, 10m, 0.1m, Start, Start.AddMinutes(10), limit, Start);

    private static ChildTrade TradeOf(ClientParentOrder order, decimal quantity, decimal price, int minute)
    {
        var request = Guid.NewGuid();
        order.OpenChild(request).ShouldBeTrue();
        return new ChildTrade(Guid.NewGuid(), request, quantity, price, Start.AddMinutes(minute));
    }

    [Fact]
    public void A_parent_order_asks_for_children_as_time_passes_rounded_down_to_the_step_of_the_request()
    {
        var order = TenOverTenMinutes();

        order.NextChildQuantity(Start).ShouldBe(0m);
        order.NextChildQuantity(Start.AddSeconds(15)).ShouldBe(0.2m);
        order.NextChildQuantity(Start.AddMinutes(3)).ShouldBe(3m);
        order.RecordChildTrade(TradeOf(order, 3m, 0.05m, 3)).ShouldBeTrue();
        order.NextChildQuantity(Start.AddMinutes(3)).ShouldBe(0m);
        order.NextChildQuantity(Start.AddMinutes(10)).ShouldBe(7m);
    }

    [Fact]
    public void One_child_is_open_at_a_time_and_a_child_closed_without_trade_frees_the_next()
    {
        var order = TenOverTenMinutes();
        var request = Guid.NewGuid();

        order.OpenChild(request).ShouldBeTrue();
        order.OpenChild(Guid.NewGuid()).ShouldBeFalse();
        order.NextChildQuantity(Start.AddMinutes(5)).ShouldBe(0m);
        order.CloseChildWithoutTrade(Guid.NewGuid()).ShouldBeFalse();
        order.CloseChildWithoutTrade(request).ShouldBeTrue();
        order.NextChildQuantity(Start.AddMinutes(5)).ShouldBe(5m);
    }

    [Fact]
    public void Each_child_trade_is_booked_exactly_once_and_the_client_follows_the_average_price()
    {
        var order = TenOverTenMinutes();
        var first = TradeOf(order, 4m, 0.05m, 4);

        order.RecordChildTrade(first).ShouldBeTrue();
        order.RecordChildTrade(first).ShouldBeFalse();
        order.RecordChildTrade(TradeOf(order, 6m, 0.06m, 10)).ShouldBeTrue();

        (order.QuantityDone, order.Remaining, order.AveragePrice, order.State).ShouldBe((10m, 0m, 0.056m, ParentOrderState.Done));
        order.Trades.Count.ShouldBe(2);
        order.NextChildQuantity(Start.AddMinutes(10)).ShouldBe(0m);
    }

    [Fact]
    public void A_trade_beyond_what_remains_outside_the_limit_or_from_another_request_is_refused()
    {
        var order = TenOverTenMinutes(limit: 0.05m);
        var request = Guid.NewGuid();
        order.OpenChild(request).ShouldBeTrue();

        order.RecordChildTrade(new ChildTrade(Guid.NewGuid(), Guid.NewGuid(), 1m, 0.05m, Start)).ShouldBeFalse();
        order.RecordChildTrade(new ChildTrade(Guid.NewGuid(), request, 11m, 0.05m, Start)).ShouldBeFalse();
        order.RecordChildTrade(new ChildTrade(Guid.NewGuid(), request, 0m, 0.05m, Start)).ShouldBeFalse();
        order.RecordChildTrade(new ChildTrade(Guid.NewGuid(), request, 1m, 0.051m, Start)).ShouldBeFalse();
        order.RecordChildTrade(new ChildTrade(Guid.NewGuid(), request, 10m, 0.05m, Start)).ShouldBeTrue();
        (order.IsWithinLimit(0.049m), TenOverTenMinutes(0.05m, ClientSide.Sell).IsWithinLimit(0.049m)).ShouldBe((true, false));
    }

    [Fact]
    public void The_trader_pauses_resumes_or_stops_it_and_an_unfinished_order_expires_after_its_deadline()
    {
        var order = TenOverTenMinutes();

        order.Pause().ShouldBeTrue();
        order.Pause().ShouldBeFalse();
        order.NextChildQuantity(Start.AddMinutes(5)).ShouldBe(0m);
        order.OpenChild(Guid.NewGuid()).ShouldBeFalse();
        order.Resume().ShouldBeTrue();
        order.Resume().ShouldBeFalse();
        order.NextChildQuantity(Start.AddMinutes(5)).ShouldBe(5m);

        order.ExpireAt(Start.AddMinutes(10).Add(ClientParentOrder.ClosingWindow)).ShouldBeFalse();
        order.NextChildQuantity(Start.AddMinutes(10).AddSeconds(30)).ShouldBe(10m);
        order.NextChildQuantity(Start.AddMinutes(10).Add(ClientParentOrder.ClosingWindow).AddTicks(1)).ShouldBe(0m);
        order.State.ShouldBe(ParentOrderState.Expired);
        (order.Stop(), order.ExpireAt(Start.AddDays(1)), order.Pause()).ShouldBe((false, false, false));

        var stopped = TenOverTenMinutes();
        stopped.Stop().ShouldBeTrue();
        (stopped.State, stopped.IsOver, stopped.Stop()).ShouldBe((ParentOrderState.Stopped, true, false));
    }

    [Fact]
    public void A_parent_order_trades_while_paused_with_the_child_it_had_opened()
    {
        var order = TenOverTenMinutes();
        var trade = TradeOf(order, 10m, 0.05m, 1);
        order.Pause().ShouldBeTrue();

        order.RecordChildTrade(trade).ShouldBeTrue();

        order.State.ShouldBe(ParentOrderState.Done);
    }

    [Theory]
    [InlineData(0, 0.1, 10, 0, ParentOrderRefusal.NothingToWork)]
    [InlineData(1, 0, 10, 0, ParentOrderRefusal.NothingToWork)]
    [InlineData(0.05, 0.1, 10, 0, ParentOrderRefusal.QuantityBelowItsStep)]
    [InlineData(1, 0.1, 0, 0, ParentOrderRefusal.DeadlineBeforeStart)]
    [InlineData(1, 0.1, 10, 10, ParentOrderRefusal.DeadlinePassed)]
    public void A_parent_order_is_refused_without_a_quantity_a_step_or_a_future_deadline(double quantity, double step, int minutes, int nowInMinutes, ParentOrderRefusal refusal)
    {
        ClientParentOrder.RefusalOf((decimal)quantity, (decimal)step, Start, Start.AddMinutes(minutes), Start.AddMinutes(nowInMinutes)).ShouldBe(refusal);
        Should.Throw<ParentOrderRefusedException>(() => ClientParentOrder.Work(Guid.NewGuid(), "client-a", Call, ClientSide.Buy, (decimal)quantity, (decimal)step, Start, Start.AddMinutes(minutes), null, Start.AddMinutes(nowInMinutes)))
            .Refusal.ShouldBe(refusal);
        ClientParentOrder.RefusalOf(0.1m, 0.1m, Start, Start.AddMinutes(1), Start).ShouldBeNull();
    }

    [Fact]
    public void A_new_order_carries_its_terms()
    {
        var order = TenOverTenMinutes(limit: 0.07m, side: ClientSide.Sell);

        (order.OrderId, order.ClientId, order.Option, order.Side, order.Quantity, order.QuantityStep, order.Schedule.Side, order.Schedule.LimitPrice, order.State)
            .ShouldBe((OrderId, "client-a", Call, ClientSide.Sell, 10m, 0.1m, HedgeSide.Sell, 0.07m, ParentOrderState.Working));
        order.OpenChildRequest.ShouldBeNull();
        order.AveragePrice.ShouldBeNull();
    }

    [Fact]
    public void A_restored_order_carries_on_from_its_state_its_open_child_and_its_trades()
    {
        var origin = new ParentOrderOrigin(OrderId, "client-a", Call, ClientSide.Buy, TenOverTenMinutes().Schedule, 0.1m);
        var openChild = Guid.NewGuid();
        var booked = new ChildTrade(Guid.NewGuid(), Guid.NewGuid(), 4m, 0.05m, Start.AddMinutes(4));

        var order = ClientParentOrder.Restored(origin, ParentOrderState.Paused, openChild, [booked]);

        (order.OrderId, order.ClientId, order.State, order.OpenChildRequest, order.QuantityDone, order.AveragePrice).ShouldBe((OrderId, "client-a", ParentOrderState.Paused, (Guid?)openChild, 4m, (decimal?)0.05m));
        order.RecordChildTrade(booked with { RequestId = openChild }).ShouldBeFalse();
        order.RecordChildTrade(new ChildTrade(Guid.NewGuid(), openChild, 6m, 0.05m, Start.AddMinutes(9))).ShouldBeTrue();
        order.State.ShouldBe(ParentOrderState.Done);
    }
}
