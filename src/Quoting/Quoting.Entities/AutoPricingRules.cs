namespace Quoting.Entities;

public sealed record AutoPricingRule(
    string? UnderlyingSymbol,
    decimal MinimumQuantity,
    int HalfSpreadInTicks,
    int SkewInTicks,
    int MinimumEdgeInTicks = 0,
    double? MinimumAbsoluteDelta = null,
    double? MaximumAbsoluteDelta = null,
    string? ClientTier = null,
    int MaximumInventorySkewInTicks = 0,
    int MaximumVegaSkewInTicks = 0,
    int EventWideningInTicks = 0)
{
    public const int MaximumTierLength = 32;

    public bool IsValid =>
        SkewInTicks is >= -AutomaticPricing.MaximumSkewInTicks and <= AutomaticPricing.MaximumSkewInTicks
        && Pricing.IsValid
        && ClientTiers.IsTierName(ClientTier)
        && MinimumQuantity >= 0
        && MinimumEdgeInTicks >= 0
        && MaximumInventorySkewInTicks is >= 0 and <= InventoryLean.MaximumTicks
        && MaximumVegaSkewInTicks is >= 0 and <= InventoryLean.MaximumTicks
        && EventWideningInTicks is >= 0 and <= EconomicEventWindow.MaximumWideningInTicks
        && (UnderlyingSymbol is null || !string.IsNullOrWhiteSpace(UnderlyingSymbol))
        && MinimumAbsoluteDelta is null or (>= 0 and <= 1)
        && MaximumAbsoluteDelta is null or (>= 0 and <= 1)
        && (MinimumAbsoluteDelta ?? 0) <= (MaximumAbsoluteDelta ?? 1);

    public bool IsForADeltaBand => MinimumAbsoluteDelta is not null || MaximumAbsoluteDelta is not null;

    public bool CoversDelta(double? absoluteDelta) =>
        !IsForADeltaBand
        || (absoluteDelta is { } delta && double.IsFinite(delta) && delta >= (MinimumAbsoluteDelta ?? 0) && delta <= (MaximumAbsoluteDelta ?? 1));

    public AutomaticPricing Pricing => PricingSkewedBy(SkewInTicks);

    public AutomaticPricing PricingLeaningAgainst(DeskInventory? inventory) =>
        PricingSkewedBy(Math.Clamp(
            SkewInTicks + InventoryLean.TicksFor(MaximumInventorySkewInTicks, inventory) + InventoryLean.VegaTicksFor(MaximumVegaSkewInTicks, inventory),
            -AutomaticPricing.MaximumSkewInTicks,
            AutomaticPricing.MaximumSkewInTicks));

    public AutomaticPricing PricingNow(DeskInventory? inventory, bool isAroundAnEvent)
    {
        var pricing = PricingLeaningAgainst(inventory);
        return isAroundAnEvent ? pricing with { HalfSpreadInTicks = pricing.HalfSpreadInTicks + EventWideningInTicks } : pricing;
    }

    private AutomaticPricing PricingSkewedBy(int skewInTicks) =>
        new(Math.Max(HalfSpreadInTicks, MinimumEdgeInTicks + Math.Abs(skewInTicks)), skewInTicks);

    public bool Covers(string underlyingSymbol, decimal quantity) =>
        quantity >= MinimumQuantity && (UnderlyingSymbol is null || string.Equals(UnderlyingSymbol, underlyingSymbol, StringComparison.OrdinalIgnoreCase));

    public bool CoversTier(string? clientTier) =>
        ClientTier is null || string.Equals(ClientTier, clientTier, StringComparison.OrdinalIgnoreCase);
}

public sealed record AutoPricingRules(IReadOnlyList<AutoPricingRule> Rules)
{
    public static readonly AutoPricingRules None = new([]);

    public const int MaximumRules = 50;

    public bool IsValid => Rules.Count <= MaximumRules && Rules.All(rule => rule.IsValid);

    public AutomaticPricing PricingFor(string underlyingSymbol, decimal quantity, double? absoluteDelta = null, string? clientTier = null, DeskInventory? inventory = null, bool isAroundAnEvent = false) =>
        Rules
            .Where(rule => rule.Pricing.IsValid && rule.Covers(underlyingSymbol, quantity) && rule.CoversDelta(absoluteDelta) && rule.CoversTier(clientTier))
            .OrderByDescending(rule => rule.ClientTier is not null)
            .ThenByDescending(rule => rule.UnderlyingSymbol is not null)
            .ThenByDescending(rule => rule.IsForADeltaBand)
            .ThenByDescending(rule => rule.MinimumQuantity)
            .Select(rule => rule.PricingNow(inventory, isAroundAnEvent))
            .FirstOrDefault() ?? AutomaticPricing.Default;
}
