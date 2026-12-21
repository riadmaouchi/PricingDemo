using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public sealed record VolatilityTermPointMessage(double YearsToExpiry, double AtTheMoneyVolatility, double? RiskReversal25Delta, double? Butterfly25Delta);

public sealed record VolatilityTermStructureMessage(long ComparedAtUnixMilliseconds, VolatilityTermPointMessage[] Points)
{
    public static VolatilityTermStructureMessage? Of(VolatilitySurfaceReading? reading) =>
        reading is null
            ? null
            : new(
                reading.ComparedAt.ToUnixTimeMilliseconds(),
                [
                    .. reading.Slices
                        .Where(slice => double.IsFinite(slice.AtTheMoneyVolatility))
                        .OrderBy(slice => slice.YearsToExpiry)
                        .Select(slice => new VolatilityTermPointMessage(slice.YearsToExpiry, slice.AtTheMoneyVolatility, slice.RiskReversal25Delta, slice.Butterfly25Delta)),
                ]);
}

public sealed record AtTheMoneyTermPointMessage(double YearsToExpiry, double AtTheMoneyVolatility)
{
    public static AtTheMoneyTermPointMessage[] Of(VolatilitySurfaceReading? reading) =>
        reading is null
            ? []
            :
            [
                .. reading.Slices
                    .Where(slice => double.IsFinite(slice.AtTheMoneyVolatility) && double.IsFinite(slice.YearsToExpiry))
                    .OrderBy(slice => slice.YearsToExpiry)
                    .Select(slice => new AtTheMoneyTermPointMessage(slice.YearsToExpiry, slice.AtTheMoneyVolatility)),
            ];
}
