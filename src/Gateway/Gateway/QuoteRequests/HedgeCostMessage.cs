using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record HedgeCostMessage(double? AtOnce, double? OverTime)
{
    public static HedgeCostMessage Of(HedgeCostView cost) => new((double?)cost.AtOnce, (double?)cost.OverTime);
}
