namespace Quoting.Entities;

public readonly record struct ScreenMarket(decimal? Bid, decimal BidAmount, decimal? Ask, decimal AskAmount)
{
    public static readonly ScreenMarket None = new(null, 0, null, 0);
}

public readonly record struct PricingConditions(
    double ModelVolatility,
    double Vega,
    double Forward,
    double SpotPrice,
    long ParametersVersion,
    string? VolatilitySource,
    string? CarrySource,
    double MarketTheoreticalValue = double.NaN,
    long DeskMarksVersion = 0,
    DateTimeOffset ValuedAt = default,
    bool IsSpotStale = false,
    bool IsExpired = false,
    double Delta = double.NaN,
    double ExactlyShiftedVolatilityPoints = 0,
    double ExactlyShiftedTheoreticalValue = double.NaN);

public readonly record struct OptionPricingInputs(double TheoreticalValue, decimal TickSize, ScreenMarket Screen, PricingConditions Conditions = default)
{
    public bool IsQuotable => double.IsFinite(TheoreticalValue) && TheoreticalValue >= 0 && TickSize > 0;

    public bool IsFreshAt(DateTimeOffset now, TimeSpan tolerance) =>
        !Conditions.IsSpotStale && !Conditions.IsExpired && (Conditions.ValuedAt == default || now - Conditions.ValuedAt <= tolerance);

    public OptionPricingInputs ShiftedBy(double volatilityPoints)
    {
        if (volatilityPoints == 0 || !double.IsFinite(TheoreticalValue))
        {
            return this;
        }

        var shiftedConditions = Conditions with { ModelVolatility = Conditions.ModelVolatility + (volatilityPoints / 100) };
        if (IsExactlyShiftedBy(volatilityPoints))
        {
            return this with { TheoreticalValue = Conditions.ExactlyShiftedTheoreticalValue, Conditions = shiftedConditions };
        }

        return double.IsFinite(Conditions.Vega)
            ? this with { TheoreticalValue = Math.Max(0, TheoreticalValue + (Conditions.Vega * volatilityPoints / 100)), Conditions = shiftedConditions }
            : this;
    }

    public OptionPricingInputs WithExactShift(double volatilityPoints, double theoreticalValue) =>
        double.IsFinite(theoreticalValue) && theoreticalValue >= 0
            ? this with { Conditions = Conditions with { ExactlyShiftedVolatilityPoints = volatilityPoints, ExactlyShiftedTheoreticalValue = theoreticalValue } }
            : this;

    private bool IsExactlyShiftedBy(double volatilityPoints) =>
        double.IsFinite(Conditions.ExactlyShiftedTheoreticalValue) && Math.Abs(Conditions.ExactlyShiftedVolatilityPoints - volatilityPoints) < 1e-9;
}

public readonly record struct LegPricingTrace(
    Guid OptionId,
    double TheoreticalValue,
    double ModelVolatility,
    double Vega,
    double Forward,
    double SpotPrice,
    long ParametersVersion,
    string? VolatilitySource,
    string? CarrySource,
    double MarketTheoreticalValue = double.NaN,
    long DeskMarksVersion = 0,
    decimal? ScreenBid = null,
    decimal? ScreenAsk = null,
    double? Delta = null)
{
    public decimal? ScreenMid => ScreenBid is { } bid && ScreenAsk is { } ask ? (bid + ask) / 2 : null;

    public static LegPricingTrace Of(Guid optionId, OptionPricingInputs inputs) =>
        new(
            optionId,
            inputs.TheoreticalValue,
            inputs.Conditions.ModelVolatility,
            inputs.Conditions.Vega,
            inputs.Conditions.Forward,
            inputs.Conditions.SpotPrice,
            inputs.Conditions.ParametersVersion,
            inputs.Conditions.VolatilitySource,
            inputs.Conditions.CarrySource,
            inputs.Conditions.MarketTheoreticalValue,
            inputs.Conditions.DeskMarksVersion,
            inputs.Screen.Bid,
            inputs.Screen.Ask,
            double.IsFinite(inputs.Conditions.Delta) ? inputs.Conditions.Delta : null);
}

public readonly record struct AutomaticQuote(decimal? Bid, decimal? Ask, int SizeTicksOnBid, int SizeTicksOnAsk)
{
    public static readonly AutomaticQuote Nothing = new(null, null, 0, 0);
}

public static class SizeAdjustment
{
    public const int MaximumTicks = 20;

    public static int TicksFor(decimal quantity, decimal screenAmount)
    {
        var coveredQuantity = screenAmount > 0 ? screenAmount : 1m;
        if (quantity <= coveredQuantity)
        {
            return 0;
        }

        var doublings = (int)Math.Ceiling(Math.Log2((double)(quantity / coveredQuantity)));
        return Math.Min(MaximumTicks, doublings);
    }
}
