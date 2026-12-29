using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Grains;

public sealed partial class RuledPricing(
    IGrainFactory grains,
    IOptions<QuotingGrainOptions> options,
    IEconomicEventSchedule economicEvents,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    ILogger<RuledPricing> logger)
{
    public const string Author = "auto-pricing rules";

    private AutoPricingRules? rulesOfTheDesk;
    private string? clientTier;
    private double? deltaOfTheRule;
    private DeskQuotingStatus? deskStatus;
    private DateTimeOffset deskStatusReadAt;

    private IQuoteBlotterGrain Desk => grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);

    public async Task PriceFirstAsync(QuoteStream request)
    {
        var described = await Desk.DescribeAutoPricingRulesAsync();
        rulesOfTheDesk = QuoteStreamMapping.ToEntity(described);
        clientTier = described.TierOf(request.ClientId);
        if (PricingBeforeAnyMarket(rulesOfTheDesk, request) is var ruled && ruled != AutomaticPricing.Default)
        {
            request.AdjustAutomaticPricing(ruled, timeProvider.GetUtcNow(), Author);
        }
    }

    public async Task<bool> ReadTheDeskWhenDueAsync(QuoteStream request)
    {
        var now = timeProvider.GetUtcNow();
        if (!request.IsOpen || rulesOfTheDesk is null || !request.IsPricedOnlyBy(Author) || now - deskStatusReadAt < options.Value.InventoryRefreshInterval)
        {
            return false;
        }

        deskStatusReadAt = now;
        try
        {
            deskStatus = await Desk.DescribeDeskAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogInventoryUnread(exception, request.RequestId);
        }

        return true;
    }

    public bool Reprices(QuoteStream request, IReadOnlyDictionary<Guid, OptionPricingInputs> legInputs)
    {
        if (rulesOfTheDesk is null
            || !request.IsPricedOnlyBy(Author)
            || PricingOfTheMoment(rulesOfTheDesk, request, legInputs) is not { } ruled
            || ruled == request.AutomaticPricing)
        {
            return false;
        }

        var pricing = request.AutomaticPricing;
        request.AdjustAutomaticPricing(ruled, timeProvider.GetUtcNow(), Author);
        return pricing != request.AutomaticPricing;
    }

    private bool IsAroundAnEvent() => options.Value.EventWindow.Holds(economicEvents.ScheduledEvents, timeProvider.GetUtcNow());

    private AutomaticPricing PricingBeforeAnyMarket(AutoPricingRules rules, QuoteStream request) =>
        rules.PricingFor(request.Option.UnderlyingSymbol, request.Quantity, clientTier: clientTier, isAroundAnEvent: IsAroundAnEvent());

    private AutomaticPricing? PricingOfTheMoment(AutoPricingRules rules, QuoteStream request, IReadOnlyDictionary<Guid, OptionPricingInputs> legInputs)
    {
        if (request.Strategy.Legs.Count != 1)
        {
            return PricingBeforeAnyMarket(rules, request);
        }

        if (!legInputs.TryGetValue(request.Option.OptionId, out var inputs) || !double.IsFinite(inputs.Conditions.Delta))
        {
            return null;
        }

        deltaOfTheRule ??= inputs.Conditions.Delta;
        var inventory = deskStatus is { } desk
            ? new DeskInventory(
                desk.Exposure?.FirstOrDefault(exposure => string.Equals(exposure.UnderlyingSymbol, request.Option.UnderlyingSymbol, StringComparison.OrdinalIgnoreCase))?.DollarDelta ?? 0m,
                desk.MaximumNetDollarDeltaPerUnderlying,
                inputs.Conditions.Delta,
                desk.NetVegaPerVolatilityPoint,
                desk.MaximumNetVegaPerVolatilityPoint,
                inputs.Conditions.Vega)
            : (DeskInventory?)null;
        return rules.PricingFor(request.Option.UnderlyingSymbol, request.Quantity, Math.Abs(deltaOfTheRule.Value), clientTier, inventory, IsAroundAnEvent());
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Desk inventory could not be read for {RequestId}; its price keeps its last lean")]
    private partial void LogInventoryUnread(Exception exception, Guid requestId);
}
