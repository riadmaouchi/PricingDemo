namespace Quoting.Entities;

public sealed record AutoPricingRule(string? UnderlyingSymbol, decimal MinimumQuantity, int HalfSpreadInTicks, int SkewInTicks, int MinimumEdgeInTicks = 0)
{
    public AutomaticPricing Pricing => new(Math.Max(HalfSpreadInTicks, MinimumEdgeInTicks + Math.Abs(SkewInTicks)), SkewInTicks);

    public bool Covers(string underlyingSymbol, decimal quantity) =>
        quantity >= MinimumQuantity && (UnderlyingSymbol is null || string.Equals(UnderlyingSymbol, underlyingSymbol, StringComparison.OrdinalIgnoreCase));
}

public sealed record AutoPricingRules(IReadOnlyList<AutoPricingRule> Rules)
{
    public static readonly AutoPricingRules None = new([]);

    public AutomaticPricing PricingFor(string underlyingSymbol, decimal quantity) =>
        Rules
            .Where(rule => rule.Pricing.IsValid && rule.Covers(underlyingSymbol, quantity))
            .OrderByDescending(rule => rule.UnderlyingSymbol is not null)
            .ThenByDescending(rule => rule.MinimumQuantity)
            .Select(rule => rule.Pricing)
            .FirstOrDefault() ?? AutomaticPricing.Default;
}
