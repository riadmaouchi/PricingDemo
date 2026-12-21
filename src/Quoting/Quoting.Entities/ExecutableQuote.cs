namespace Quoting.Entities;

public enum PricingMode
{
    Automatic,
    Manual,
}

public sealed record AutomaticPricing(int HalfSpreadInTicks, int SkewInTicks)
{
    public const int MaximumSkewInTicks = 50;

    public static readonly AutomaticPricing Default = new(HalfSpreadInTicks: 1, SkewInTicks: 0);

    public bool IsValid => HalfSpreadInTicks >= 1 && Math.Abs(SkewInTicks) <= MaximumSkewInTicks;
}

public readonly record struct ExecutableQuote(
    decimal? Bid,
    decimal? Ask,
    decimal Quantity,
    long Version,
    DateTimeOffset QuotedAt,
    DateTimeOffset ValidUntil,
    int SizeTicksOnBid = 0,
    int SizeTicksOnAsk = 0,
    double VolatilityShift = 0,
    IReadOnlyList<LegPricingTrace>? PricedWith = null)
{
    public decimal? PriceFor(ClientSide side) => side == ClientSide.Buy ? Ask : Bid;
}

public sealed record Trade(
    Guid TradeId,
    Guid RequestId,
    string ClientId,
    QuotedOption Option,
    ClientSide Side,
    decimal Quantity,
    decimal Price,
    long QuoteVersion,
    DateTimeOffset ExecutedAt,
    double VolatilityShift = 0,
    IReadOnlyList<LegPricingTrace>? PricedWith = null,
    PackageDeltaHedge? DeltaHedge = null)
{
    public decimal? ScreenMidOf(IReadOnlyList<StrategyLeg> legs)
    {
        if (PricedWith is not { Count: > 0 } trace || legs.Count == 0)
        {
            return null;
        }

        var packageMid = 0m;
        foreach (var leg in legs)
        {
            if (trace.FirstOrDefault(priced => priced.OptionId == leg.Option.OptionId).ScreenMid is not { } mid)
            {
                return null;
            }

            packageMid += leg.Sign * leg.Ratio * mid;
        }

        return packageMid;
    }
}
