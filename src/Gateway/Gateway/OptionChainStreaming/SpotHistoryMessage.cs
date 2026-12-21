using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public sealed record SpotHistoryMessage(long[] SampledAtUnixMilliseconds, double[] Prices, double? PriceADayBefore, double? Spot = null)
{
    public static SpotHistoryMessage Of(SpotHistoryReading reading) =>
        new([.. reading.SampledAt.Select(sampledAt => sampledAt.ToUnixTimeMilliseconds())], reading.Prices, reading.PriceADayBefore, reading.Spot);
}
