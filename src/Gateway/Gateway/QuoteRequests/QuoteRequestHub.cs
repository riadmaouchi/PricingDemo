using System.Runtime.CompilerServices;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

[Authorize]
public sealed class QuoteRequestHub(IGrainFactory grainFactory, IOptions<ClientSiteOptions> clientSite) : ClientQuoteRequestHub(grainFactory, clientSite)
{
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
    public Task<int> HaltQuoting(string reason) => Translated(() => Desk.HaltQuotingAsync(reason, DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task ResumeQuoting() => Translated(() => Desk.ResumeQuotingAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public Task ReportPresence() => Translated(() => Desk.ReportPresenceAsync(DecidedBy));

    [Authorize(Policy = DeskRoles.TraderPolicy)]
    public async Task<DeskQuotingMessage> DescribeDesk() => DeskQuotingMessage.Of(await Desk.DescribeDeskAsync());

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
    public Task<string?> SetClientTier(string clientId, string? tier) => Desk.SetClientTierAsync(clientId, tier, DecidedBy);

    private IQuoteBlotterGrain Desk => Grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
}
