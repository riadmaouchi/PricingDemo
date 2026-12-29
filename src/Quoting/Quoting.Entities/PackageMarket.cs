namespace Quoting.Entities;

public sealed class PackageMarket
{
    public const string VolatilityFromTheCalibration = "Parameters";
    public const double CalibratedVolatilityUncertaintyInPoints = 5;

    private readonly QuotedStrategy strategy;
    private readonly Dictionary<Guid, OptionPricingInputs> quotedLegInputs;
    private readonly Dictionary<Guid, OptionPricingInputs> legInputs;

    private PackageMarket(QuotedStrategy strategy, IReadOnlyDictionary<Guid, OptionPricingInputs> quotedLegInputs, double volatilityShift)
    {
        this.strategy = strategy;
        this.quotedLegInputs = [with(quotedLegInputs)];
        legInputs = quotedLegInputs.ToDictionary(entry => entry.Key, entry => entry.Value.ShiftedBy(volatilityShift));
        Package = strategy.PackageInputs(legInputs);
    }

    public static PackageMarket UnknownFor(QuotedStrategy strategy) => new(strategy, new Dictionary<Guid, OptionPricingInputs>(), 0);

    public static PackageMarket Of(QuotedStrategy strategy, IReadOnlyDictionary<Guid, OptionPricingInputs> legInputs, double volatilityShift) => new(strategy, legInputs, volatilityShift);

    public PackageMarket ShiftedBy(double volatilityPoints, IReadOnlyDictionary<Guid, OptionPricingInputs>? exactlyShiftedLegInputs) =>
        new(strategy, exactlyShiftedLegInputs is not null && exactlyShiftedLegInputs.Keys.All(quotedLegInputs.ContainsKey) ? exactlyShiftedLegInputs : quotedLegInputs, volatilityPoints);

    public OptionPricingInputs Package { get; }

    public IReadOnlyDictionary<Guid, OptionPricingInputs> LegInputs => legInputs;

    public bool IsQuotable => strategy.IsSingleOption ? Package.IsQuotable : double.IsFinite(Package.TheoreticalValue);

    public OptionPricingInputs InputsOf(StrategyLeg leg) => legInputs.TryGetValue(leg.Option.OptionId, out var inputs) ? inputs : Package;

    public bool IsFreshAt(DateTimeOffset now, TimeSpan tolerance) => quotedLegInputs.Values.All(inputs => inputs.IsFreshAt(now, tolerance));

    public IReadOnlyList<LegPricingTrace> Trace() =>
        [.. strategy.Legs.Where(leg => legInputs.ContainsKey(leg.Option.OptionId)).Select(leg => LegPricingTrace.Of(leg.Option.OptionId, legInputs[leg.Option.OptionId]))];

    public int UncalibratedVolatilityTicks()
    {
        if (Package.TickSize is not > 0)
        {
            return 0;
        }

        var uncertainValue = strategy.Legs
            .Where(leg => legInputs.TryGetValue(leg.Option.OptionId, out var inputs) && inputs.Conditions.VolatilitySource == VolatilityFromTheCalibration && double.IsFinite(inputs.Conditions.Vega))
            .Sum(leg => leg.Ratio * Math.Abs(legInputs[leg.Option.OptionId].Conditions.Vega) * CalibratedVolatilityUncertaintyInPoints / 100);
        return (int)Math.Ceiling(decimal.Round((decimal)uncertainValue, 8) / Package.TickSize);
    }
}
