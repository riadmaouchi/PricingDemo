using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

[GenerateSerializer]
[Alias("Quoting.ClientParentOrderRecord")]
public sealed class ClientParentOrderRecord
{
    [Id(0)]
    public ParentOrderTerms? Terms { get; set; }

    [Id(1)]
    public string State { get; set; } = nameof(ParentOrderState.Working);

    [Id(2)]
    public Guid? OpenChildRequest { get; set; }

    [Id(3)]
    public decimal OpenChildQuantity { get; set; }

    [Id(4)]
    public List<ParentOrderTradeLine> Trades { get; set; } = [];

    [Id(5)]
    public string? Refusal { get; set; }
}

public sealed partial class ClientParentOrderGrain(
    [PersistentState("client-parent-order", QuotingStorage.Name)] IPersistentState<ClientParentOrderRecord> record,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    IOptions<QuotingGrainOptions> options,
    ILogger<ClientParentOrderGrain> logger) : Grain, IClientParentOrderGrain, IRemindable
{
    public const string ChildrenReminder = "client-parent-order-children";

    private static readonly TimeSpan ReminderPeriod = TimeSpan.FromMinutes(1);

    private ClientParentOrder? order;
    private IGrainTimer? working;

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        if (record.State.Terms is { } terms && record.State.Refusal is null && Enum.TryParse<ClientSide>(terms.Side, out var side))
        {
            order = ClientParentOrder.Restored(
                new ParentOrderOrigin(this.GetPrimaryKey(), terms.ClientId, OptionOf(terms), side, ScheduleOf(terms, side), terms.QuantityStep),
                Enum.Parse<ParentOrderState>(record.State.State),
                record.State.OpenChildRequest,
                record.State.Trades.Select(trade => new ChildTrade(trade.RequestId, trade.RequestId, trade.Quantity, trade.Price, trade.At)));
            if (!order.IsOver)
            {
                StartWorking();
            }
        }

        return Task.CompletedTask;
    }

    public async Task<ParentOrderView> StartAsync(ParentOrderTerms terms)
    {
        if (record.State.Terms is not null)
        {
            return View();
        }

        record.State.Terms = terms;
        if (!Enum.TryParse<ClientSide>(terms.Side, ignoreCase: false, out var side) || !Enum.IsDefined(side))
        {
            throw new ArgumentException($"Side {terms.Side} is unknown.", nameof(terms));
        }

        if (ClientParentOrder.RefusalOf(terms.Quantity, terms.QuantityStep, terms.StartsAt, terms.EndsAt, timeProvider.GetUtcNow()) is { } refusal)
        {
            record.State.Refusal = refusal.ToString();
            await record.WriteStateAsync();
            return View();
        }

        order = ClientParentOrder.Work(this.GetPrimaryKey(), terms.ClientId, OptionOf(terms), side, terms.Quantity, terms.QuantityStep, terms.StartsAt, terms.EndsAt, terms.LimitPrice, timeProvider.GetUtcNow());
        await PersistAsync();
        await this.RegisterOrUpdateReminder(ChildrenReminder, ReminderPeriod, ReminderPeriod, CancellationToken.None);
        await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).FollowParentOrderAsync(new FollowedParentOrder(this.GetPrimaryKey(), terms.ClientId));
        StartWorking();
        LogStarted(this.GetPrimaryKey(), terms.ClientId, terms.Side, terms.Quantity, terms.UnderlyingSymbol);
        return View();
    }

    public Task<ParentOrderView> PauseAsync(string decidedBy) => ChangeAsync(current => current.Pause(), decidedBy);

    public Task<ParentOrderView> ResumeAsync(string decidedBy) => ChangeAsync(current => current.Resume(), decidedBy);

    public Task<ParentOrderView> StopAsync(string decidedBy) => ChangeAsync(current => current.Stop(), decidedBy);

    public Task<ParentOrderView> DescribeAsync() => Task.FromResult(View());

    public async Task ReceiveReminder(string reminderName, TickStatus status)
    {
        if (order is null || order.IsOver)
        {
            await StopRemindingAsync();
        }
    }

    private async Task<ParentOrderView> ChangeAsync(Func<ClientParentOrder, bool> change, string decidedBy)
    {
        var openChild = order?.OpenChildRequest;
        if (order is null || !change(order))
        {
            return View();
        }

        if (order.IsOver && openChild is { } child)
        {
            await CancelChildAsync(child);
        }

        await PersistAsync();
        if (order.IsOver)
        {
            await StopRemindingAsync();
        }

        LogChanged(this.GetPrimaryKey(), order.State.ToString(), decidedBy);
        return View();
    }

    private async Task CancelChildAsync(Guid requestId)
    {
        var child = GrainFactory.GetGrain<IQuoteStreamGrain>(requestId);
        await child.CancelAsync();
        var view = await child.DescribeAsync();
        var now = timeProvider.GetUtcNow();
        if (Enum.TryParse<QuoteStreamStatus>(view.Status, out var status)
            && order!.DecideOn(MarketOf(view, status), now) is { Step: ChildStep.RecordTrade, Price: { } traded })
        {
            await RecordTradeAsync(requestId, view.Quantity, traded, now);
        }
        else
        {
            await CloseChildAsync(requestId);
        }
    }

    private static ChildMarket MarketOf(QuoteStreamView view, QuoteStreamStatus status) =>
        new(status, view.Bid, view.Ask, view.ValidUntil, Enum.TryParse<ClientSide>(view.TradeSide, out var side) ? side : null, view.TradePrice);

    private void StartWorking() =>
        working ??= this.RegisterGrainTimer(WorkAsync, new GrainTimerCreationOptions(TimeSpan.Zero, options.Value.ParentOrderChildInterval) { KeepAlive = true });

    private async Task WorkAsync(CancellationToken cancellationToken)
    {
        if (order is null || record.State.Terms is not { } terms)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        if (order.OpenChildRequest is { } openChild)
        {
            await FollowChildAsync(terms, openChild, now);
        }
        else if (order.NextChildQuantity(now) is var quantity && quantity > 0m)
        {
            await OpenChildAsync(terms, quantity);
        }

        if (order.IsOver)
        {
            await PersistAsync();
            await StopRemindingAsync();
        }
    }

    private async Task OpenChildAsync(ParentOrderTerms terms, decimal quantity)
    {
        var requestId = Guid.CreateVersion7();
        order!.OpenChild(requestId);
        record.State.OpenChildQuantity = quantity;
        await PersistAsync();
        await FollowChildAsync(terms, requestId, timeProvider.GetUtcNow());
    }

    private async Task FollowChildAsync(ParentOrderTerms terms, Guid requestId, DateTimeOffset now)
    {
        if (order is null)
        {
            return;
        }

        var child = GrainFactory.GetGrain<IQuoteStreamGrain>(requestId);
        QuoteStreamView view;
        try
        {
            view = await child.OpenAsync(ChildRequestOf(terms, record.State.OpenChildQuantity));
        }
        catch (QuoteRequestRefusedException refused)
        {
            LogChildRefused(this.GetPrimaryKey(), refused.Message);
            await CloseChildAsync(requestId);
            return;
        }

        if (!Enum.TryParse<QuoteStreamStatus>(view.Status, out var status))
        {
            return;
        }

        var decision = order.DecideOn(MarketOf(view, status), now);
        if (decision is { Step: ChildStep.Hit, Price: { } seen }
            && await child.AcceptAsync(view.QuoteVersion, order.Side.ToString(), seen) is { IsAccepted: true, Price: { } paid })
        {
            await RecordTradeAsync(requestId, view.Quantity, paid, now);
        }
        else if (decision is { Step: ChildStep.RecordTrade, Price: { } traded })
        {
            await RecordTradeAsync(requestId, view.Quantity, traded, now);
        }
        else if (decision.Step == ChildStep.Close)
        {
            await CloseChildAsync(requestId);
        }
    }

    private async Task RecordTradeAsync(Guid requestId, decimal quantity, decimal price, DateTimeOffset now)
    {
        if (order!.RecordChildTrade(new ChildTrade(requestId, requestId, quantity, price, now)))
        {
            record.State.Trades.Add(new ParentOrderTradeLine(requestId, quantity, price, now));
            record.State.OpenChildQuantity = 0m;
            await PersistAsync();
        }
    }

    private async Task CloseChildAsync(Guid requestId)
    {
        if (order!.CloseChildWithoutTrade(requestId))
        {
            record.State.OpenChildQuantity = 0m;
            await PersistAsync();
        }
    }

    private async Task PersistAsync()
    {
        if (order is not null)
        {
            record.State.State = order.State.ToString();
            record.State.OpenChildRequest = order.OpenChildRequest;
        }

        await record.WriteStateAsync();
    }

    private async Task StopRemindingAsync()
    {
        working?.Dispose();
        working = null;
        if (await this.GetReminder(ChildrenReminder, CancellationToken.None) is { } reminder)
        {
            await this.UnregisterReminder(reminder, CancellationToken.None);
        }
    }

    private ParentOrderView View() => new(
        this.GetPrimaryKey(),
        record.State.Terms,
        record.State.Refusal is null ? order?.State.ToString() ?? record.State.State : "Refused",
        order?.QuantityDone ?? 0m,
        order?.AveragePrice,
        order?.OpenChildRequest,
        record.State.Trades,
        record.State.Refusal,
        [.. (order?.AllowedActions ?? []).Select(action => action.ToString())]);

    private static StreamRequest ChildRequestOf(ParentOrderTerms terms, decimal quantity) =>
        new(terms.ClientId, terms.OptionId, terms.UnderlyingSymbol, terms.ExpiryDate, terms.Strike, terms.Right, quantity, ClientName: terms.ClientName);

    private static QuotedOption OptionOf(ParentOrderTerms terms) =>
        new(terms.OptionId, terms.UnderlyingSymbol, terms.ExpiryDate, terms.Strike, Enum.Parse<QuotedRight>(terms.Right));

    private static SlicingSchedule ScheduleOf(ParentOrderTerms terms, ClientSide side) =>
        new(SlicingStrategy.Twap, side == ClientSide.Buy ? HedgeSide.Buy : HedgeSide.Sell, terms.Quantity, terms.StartsAt, terms.EndsAt, terms.LimitPrice, 0m, null);

    [LoggerMessage(Level = LogLevel.Information, Message = "Client parent order {OrderId} started for {ClientId}: {Side} {Quantity} on {Underlying}")]
    private partial void LogStarted(Guid orderId, string clientId, string side, decimal quantity, string underlying);

    [LoggerMessage(Level = LogLevel.Information, Message = "Client parent order {OrderId} is {State}, decided by {DecidedBy}")]
    private partial void LogChanged(Guid orderId, string state, string decidedBy);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Client parent order {OrderId} could not open a child request: {Reason}")]
    private partial void LogChildRefused(Guid orderId, string reason);
}
