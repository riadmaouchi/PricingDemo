namespace Quoting.Entities;

public enum ParentOrderAction
{
    Pause,
    Resume,
    Stop,
}

public enum ParentOrderState
{
    Working,
    Paused,
    Done,
    Stopped,
    Expired,
}

public enum ParentOrderRefusal
{
    NothingToWork,
    QuantityBelowItsStep,
    DeadlineBeforeStart,
    DeadlinePassed,
}

public sealed record ChildTrade(Guid TradeId, Guid RequestId, decimal Quantity, decimal Price, DateTimeOffset At);

public enum ChildStep
{
    Wait,
    Hit,
    RecordTrade,
    Close,
}

public readonly record struct ChildMarket(QuoteStreamStatus Status, decimal? Bid, decimal? Ask, DateTimeOffset? ValidUntil, ClientSide? TradeSide, decimal? TradePrice);

public readonly record struct ChildDecision(ChildStep Step, decimal? Price);

public sealed record ParentOrderOrigin(Guid OrderId, string ClientId, QuotedOption Option, ClientSide Side, SlicingSchedule Schedule, decimal QuantityStep);

public sealed class ClientParentOrder
{
    public static readonly TimeSpan ClosingWindow = HedgeOrder.ClosingWindow;

    private readonly List<ChildTrade> trades = [];

    private ClientParentOrder(Guid orderId, string clientId, QuotedOption option, ClientSide side, SlicingSchedule schedule, decimal quantityStep)
    {
        OrderId = orderId;
        ClientId = clientId;
        Option = option;
        Side = side;
        Schedule = schedule;
        QuantityStep = quantityStep;
    }

    public Guid OrderId { get; }

    public string ClientId { get; }

    public QuotedOption Option { get; }

    public ClientSide Side { get; }

    public SlicingSchedule Schedule { get; }

    public decimal QuantityStep { get; }

    public decimal Quantity => Schedule.Units;

    public ParentOrderState State { get; private set; } = ParentOrderState.Working;

    public Guid? OpenChildRequest { get; private set; }

    public IReadOnlyList<ChildTrade> Trades => trades;

    public decimal QuantityDone => trades.Sum(trade => trade.Quantity);

    public decimal Remaining => Quantity - QuantityDone;

    public decimal? AveragePrice => QuantityDone > 0m ? trades.Sum(trade => trade.Quantity * trade.Price) / QuantityDone : null;

    public bool IsOver => State is ParentOrderState.Done or ParentOrderState.Stopped or ParentOrderState.Expired;

    public IReadOnlyList<ParentOrderAction> AllowedActions => State switch
    {
        ParentOrderState.Working => [ParentOrderAction.Pause, ParentOrderAction.Stop],
        ParentOrderState.Paused => [ParentOrderAction.Resume, ParentOrderAction.Stop],
        _ => [],
    };

    public static ParentOrderRefusal? RefusalOf(decimal quantity, decimal quantityStep, DateTimeOffset startsAt, DateTimeOffset endsAt, DateTimeOffset now) =>
        quantity <= 0m || quantityStep <= 0m ? ParentOrderRefusal.NothingToWork
        : quantity < quantityStep ? ParentOrderRefusal.QuantityBelowItsStep
        : endsAt <= startsAt ? ParentOrderRefusal.DeadlineBeforeStart
        : endsAt <= now ? ParentOrderRefusal.DeadlinePassed
        : null;

    public static ClientParentOrder Work(
        Guid orderId,
        string clientId,
        QuotedOption option,
        ClientSide side,
        decimal quantity,
        decimal quantityStep,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        decimal? limitPrice,
        DateTimeOffset now)
    {
        if (RefusalOf(quantity, quantityStep, startsAt, endsAt, now) is { } refusal)
        {
            throw new ParentOrderRefusedException(refusal);
        }

        var schedule = new SlicingSchedule(SlicingStrategy.Twap, side == ClientSide.Buy ? HedgeSide.Buy : HedgeSide.Sell, quantity, startsAt, endsAt, limitPrice, 0m, null);
        return new ClientParentOrder(orderId, clientId, option, side, schedule, quantityStep);
    }

    public static ClientParentOrder Restored(ParentOrderOrigin origin, ParentOrderState state, Guid? openChildRequest, IEnumerable<ChildTrade> trades)
    {
        var order = new ClientParentOrder(origin.OrderId, origin.ClientId, origin.Option, origin.Side, origin.Schedule, origin.QuantityStep) { State = state, OpenChildRequest = openChildRequest };
        order.trades.AddRange(trades);
        return order;
    }

    public decimal NextChildQuantity(DateTimeOffset now)
    {
        ExpireAt(now);
        if (State is not ParentOrderState.Working || OpenChildRequest is not null || now < Schedule.StartsAt)
        {
            return 0m;
        }

        var behind = Math.Min(Schedule.TargetDoneAt(now), Quantity) - QuantityDone;
        return StepsOf(decimal.Round(Math.Min(behind, Remaining), 8, MidpointRounding.ToEven));
    }

    public bool IsWithinLimit(decimal price) => Schedule.IsWithinLimit(price);

    public ChildDecision DecideOn(ChildMarket child, DateTimeOffset now)
    {
        var clientPrice = Side == ClientSide.Buy ? child.Ask : child.Bid;
        return child switch
        {
            { Status: QuoteStreamStatus.Accepted, TradeSide: { } side } when side != Side => new ChildDecision(ChildStep.Close, null),
            { Status: QuoteStreamStatus.Accepted, TradePrice: { } traded } => new ChildDecision(ChildStep.RecordTrade, traded),
            { Status: QuoteStreamStatus.Streaming } when clientPrice is { } price && child.ValidUntil > now && IsWithinLimit(price) => new ChildDecision(ChildStep.Hit, price),
            { Status: QuoteStreamStatus.Expired or QuoteStreamStatus.Rejected or QuoteStreamStatus.Cancelled } => new ChildDecision(ChildStep.Close, null),
            _ => new ChildDecision(ChildStep.Wait, null),
        };
    }

    public bool OpenChild(Guid requestId)
    {
        if (State is not ParentOrderState.Working || OpenChildRequest is not null)
        {
            return false;
        }

        OpenChildRequest = requestId;
        return true;
    }

    public bool RecordChildTrade(ChildTrade trade)
    {
        if (trades.Any(known => known.TradeId == trade.TradeId))
        {
            return false;
        }

        if (trade.RequestId != OpenChildRequest || trade.Quantity <= 0m || trade.Quantity > Remaining)
        {
            return false;
        }

        trades.Add(trade);
        OpenChildRequest = null;
        if (Remaining <= 0m && State is ParentOrderState.Working or ParentOrderState.Paused)
        {
            State = ParentOrderState.Done;
        }

        return true;
    }

    public bool CloseChildWithoutTrade(Guid requestId)
    {
        if (OpenChildRequest != requestId)
        {
            return false;
        }

        OpenChildRequest = null;
        return true;
    }

    public bool Pause() => Move(ParentOrderState.Working, ParentOrderState.Paused);

    public bool Resume() => Move(ParentOrderState.Paused, ParentOrderState.Working);

    public bool Stop()
    {
        if (IsOver)
        {
            return false;
        }

        State = ParentOrderState.Stopped;
        return true;
    }

    public bool ExpireAt(DateTimeOffset now)
    {
        if (IsOver || now <= Schedule.EndsAt + ClosingWindow)
        {
            return false;
        }

        State = ParentOrderState.Expired;
        return true;
    }

    private decimal StepsOf(decimal quantity) =>
        quantity < QuantityStep ? 0m : decimal.Floor(quantity / QuantityStep) * QuantityStep;

    private bool Move(ParentOrderState from, ParentOrderState to)
    {
        if (State != from)
        {
            return false;
        }

        State = to;
        return true;
    }
}

public sealed class ParentOrderRefusedException(ParentOrderRefusal refusal)
    : Exception($"The parent order is refused: {refusal}.")
{
    public ParentOrderRefusal Refusal { get; } = refusal;
}
