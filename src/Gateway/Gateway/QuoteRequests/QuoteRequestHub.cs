using System.Runtime.CompilerServices;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

[Authorize]
public sealed class QuoteRequestHub(IGrainFactory grainFactory, IOptions<ClientSiteOptions> clientSite, TimeProvider timeProvider) : ClientQuoteRequestHub(grainFactory, clientSite, timeProvider)
{
    public const int LongestHedgeOrderInMinutes = 24 * 60;

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async IAsyncEnumerable<BlotterChangesMessage> WatchBlotter([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var changes in Desk.WatchChangesAsync(cancellationToken))
        {
            yield return BlotterChangesMessage.Of(changes);
        }
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task AdjustAutomaticPricing(Guid requestId, int halfSpreadInTicks, int skewInTicks) =>
        Translated(() => StreamOf(requestId).AdjustAutomaticPricingAsync(halfSpreadInTicks, skewInTicks, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task ShiftVolatility(Guid requestId, double volatilityPoints) =>
        Translated(() => StreamOf(requestId).ShiftVolatilityAsync(volatilityPoints, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task PriceManually(Guid requestId, string? bid, string? ask)
    {
        var manualBid = OptionalAmountOf(bid);
        var manualAsk = OptionalAmountOf(ask);
        var decidedBy = DecidedBy;
        return Translated(() => StreamOf(requestId).PriceManuallyAsync(manualBid, manualAsk, decidedBy));
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task PriceByLeg(Guid requestId, LegQuoteMessage[] legs)
    {
        if (legs is not { Length: >= 2 and <= 4 })
        {
            throw new HubException("A package priced by leg has between 2 and 4 legs.");
        }

        var lines = legs.Select(leg => new LegQuoteLine(leg.OptionId, AmountOf(leg.Bid), AmountOf(leg.Ask))).ToArray();
        var decidedBy = DecidedBy;
        return Translated(() => StreamOf(requestId).PriceByLegAsync(lines, decidedBy));
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task Pull(Guid requestId) => Translated(() => StreamOf(requestId).PullAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task Resume(Guid requestId) => Translated(() => StreamOf(requestId).ResumeAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task Reject(Guid requestId, string reason) => Translated(() => StreamOf(requestId).RejectAsync(reason, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task TakeOn(Guid requestId)
    {
        var trader = DecidedBy;
        return Translated(() => StreamOf(requestId).AssignAsync(trader, trader));
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task HandOver(Guid requestId, string colleague)
    {
        var present = (await Desk.DescribeDeskAsync()).PresentTraders ?? [];
        if (!present.Contains(colleague, StringComparer.Ordinal))
        {
            throw new HubException("A request is handed over to a trader who is present.");
        }

        var decidedBy = DecidedBy;
        await Translated(() => StreamOf(requestId).AssignAsync(colleague, decidedBy));
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task Release(Guid requestId) => Translated(() => StreamOf(requestId).AssignAsync(null, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task<int> HaltQuoting(string reason) => Translated(() => Desk.HaltQuotingAsync(reason, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task ResumeQuoting() => Translated(() => Desk.ResumeQuotingAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task ReportPresence() => Translated(() => Desk.ReportPresenceAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<DeskQuotingMessage> DescribeDesk() => DeskQuotingMessage.Of(await Desk.DescribeDeskAsync(), ClientId, DecidedBy);

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task<string?> AskLimitRaise(string limit, string raisedTo, string reason) =>
        Desk.AskLimitRaiseAsync(limit, AmountOf(raisedTo), reason, ClientId, DecidedBy);

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task<string?> ApproveLimitRaise(Guid raiseId) => Desk.ApproveLimitRaiseAsync(raiseId, ClientId, DecidedBy);

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task<string?> EndLimitRaise(Guid raiseId) => Desk.EndLimitRaiseAsync(raiseId, DecidedBy);

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<AutoPricingRulesMessage> DescribeAutoPricingRules() => AutoPricingRulesMessage.Of(await Desk.DescribeAutoPricingRulesAsync());

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task<string?> SetAutoPricingRules(AutoPricingRuleMessage[] rules) =>
        AutoPricingRuleMessage.ToLines(rules) is { } lines
            ? Desk.SetAutoPricingRulesAsync(lines, DecidedBy)
            : Task.FromResult<string?>(IQuoteBlotterGrain.InvalidAutoPricingRules);

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HedgeOutcomeMessage> Hedge(string underlyingSymbol, string side, string units)
    {
        if (!QuoteStreamMessages.TryParseAmount(units, out var hedgedUnits))
        {
            throw new HubException("The units must be a decimal number.");
        }

        return HedgeOutcomeMessage.Of(await Translated(() => Desk.HedgeAsync(underlyingSymbol, side, hedgedUnits, DecidedBy)));
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HedgeCostMessage> EstimateHedgeCost(string underlyingSymbol, string side, string units, int durationInMinutes)
    {
        if (!QuoteStreamMessages.TryParseAmount(units, out var hedgedUnits) || durationInMinutes is < 1 or > LongestHedgeOrderInMinutes)
        {
            throw new HubException($"The units must be a decimal number and the duration between 1 and {LongestHedgeOrderInMinutes} minutes.");
        }

        return HedgeCostMessage.Of(await Grains.GetGrain<IHedgeCostGrain>(underlyingSymbol.Trim().ToUpperInvariant()).EstimateAsync(side, hedgedUnits, TimeSpan.FromMinutes(durationInMinutes)));
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HedgeOrderMessage> StartHedgeOrder(HedgeOrderRequestMessage request)
    {
        if (request.DurationInMinutes is < 1 or > LongestHedgeOrderInMinutes)
        {
            throw new HubException($"The duration must be between 1 and {LongestHedgeOrderInMinutes} minutes.");
        }

        var startsAt = Now;
        var terms = new HedgeOrderTerms(
            request.UnderlyingSymbol.Trim().ToUpperInvariant(),
            request.Side,
            AmountOf(request.Units),
            request.Strategy,
            startsAt,
            startsAt.AddMinutes(request.DurationInMinutes),
            OptionalAmountOf(request.LimitPrice),
            DecidedBy,
            OptionalAmountOf(request.ParticipationRate) ?? 0m,
            OptionalAmountOf(request.ShownSize));
        try
        {
            return HedgeOrderMessage.Of(await HedgeOrderOf(Guid.CreateVersion7()).StartAsync(terms));
        }
        catch (ArgumentException)
        {
            throw new HubException($"Side {request.Side} or strategy {request.Strategy} is unknown.");
        }
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HedgeOrderMessage> PauseHedgeOrder(Guid orderId) => HedgeOrderMessage.Of(await HedgeOrderOf(orderId).PauseAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HedgeOrderMessage> ResumeHedgeOrder(Guid orderId) => HedgeOrderMessage.Of(await HedgeOrderOf(orderId).ResumeAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HedgeOrderMessage> CancelHedgeOrder(Guid orderId) => HedgeOrderMessage.Of(await HedgeOrderOf(orderId).CancelAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HedgeOrderMessage[]> DescribeHedgeOrders()
    {
        var orderIds = await Desk.DescribeHedgeOrdersAsync();
        var views = await Task.WhenAll(orderIds.Select(orderId => HedgeOrderOf(orderId).DescribeAsync()));
        return [.. views.Where(view => view.Terms is not null).Select(HedgeOrderMessage.Of)];
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<DeskStressMessage> DescribeDeskStress() =>
        DeskStressMessage.Of(await Grains.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).MeasureAsync());

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<ValueAtRiskMessage> DescribeValueAtRisk() =>
        ValueAtRiskMessage.Of(await Grains.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).MeasureValueAtRiskAsync());

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<HedgeResultMessage> DescribeHedgeResult(long sinceUnixMilliseconds) =>
        HedgeResultMessage.Of(await Desk.DescribeHedgeResultAsync(DateTimeOffset.FromUnixTimeMilliseconds(sinceUnixMilliseconds)));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<StressHedgesMessage?> ProposeStressHedges(string underlyingSymbol) =>
        await Grains.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).ProposeHedgesAsync(underlyingSymbol.Trim().ToUpperInvariant()) is { } hedges ? StressHedgesMessage.Of(hedges) : null;

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<TradeRiskMessage?> DescribeTradeRisk(Guid requestId) =>
        await Translated(() => StreamOf(requestId).DescribeTradeRiskAsync()) is { } risk ? TradeRiskMessage.Of(risk) : null;

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<ParentOrderMessage[]> DescribeDeskParentOrders()
    {
        var followed = await Desk.DescribeParentOrdersAsync();
        var views = await Task.WhenAll(followed.Select(order => ParentOrderOf(order.OrderId).DescribeAsync()));
        return [.. views.Where(view => view.Terms is not null).Select(ParentOrderMessage.ForDesk)];
    }

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<ParentOrderMessage> PauseParentOrder(Guid orderId) => ParentOrderMessage.ForDesk(await ParentOrderOf(orderId).PauseAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<ParentOrderMessage> ResumeParentOrder(Guid orderId) => ParentOrderMessage.ForDesk(await ParentOrderOf(orderId).ResumeAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<ParentOrderMessage> StopParentOrder(Guid orderId) => ParentOrderMessage.ForDesk(await ParentOrderOf(orderId).StopAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task<string?> SetClientTier(string clientId, string? tier) => Desk.SetClientTierAsync(clientId, tier, DecidedBy);

    private IHedgeOrderGrain HedgeOrderOf(Guid orderId) => Grains.GetGrain<IHedgeOrderGrain>(orderId);

    private IQuoteBlotterGrain Desk => Grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
}
