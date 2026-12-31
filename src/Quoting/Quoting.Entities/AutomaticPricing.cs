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

    public bool IsValid => HalfSpreadInTicks >= 1 && SkewInTicks is >= -MaximumSkewInTicks and <= MaximumSkewInTicks;

    public AutomaticQuote PricesFor(OptionPricingInputs inputs, decimal quantity, bool isPackage = false)
    {
        if (isPackage ? !double.IsFinite(inputs.TheoreticalValue) || inputs.TickSize is not > 0 : !inputs.IsQuotable)
        {
            return AutomaticQuote.Nothing;
        }

        var tickSize = inputs.TickSize;
        var value = decimal.Round((decimal)inputs.TheoreticalValue, 8);
        var center = TickGrid.Nearest(value + (SkewInTicks * tickSize), tickSize);
        var sizeTicksOnBid = SizeAdjustment.TicksFor(quantity, inputs.Screen.BidAmount);
        var sizeTicksOnAsk = SizeAdjustment.TicksFor(quantity, inputs.Screen.AskAmount);
        var bid = center - ((HalfSpreadInTicks + sizeTicksOnBid) * tickSize);
        var ask = center + ((HalfSpreadInTicks + sizeTicksOnAsk) * tickSize);
        if (sizeTicksOnBid == 0 && inputs.Screen.Bid is { } screenBid && TickGrid.Down(screenBid, tickSize) is var matchedBid && matchedBid > bid && matchedBid < value)
        {
            bid = matchedBid;
        }

        if (sizeTicksOnAsk == 0 && inputs.Screen.Ask is { } screenAsk && TickGrid.Up(screenAsk, tickSize) is var matchedAsk && matchedAsk < ask && matchedAsk > value)
        {
            ask = matchedAsk;
        }

        if (isPackage)
        {
            return new AutomaticQuote(bid, ask, sizeTicksOnBid, sizeTicksOnAsk);
        }

        decimal? executableBid = bid >= tickSize ? bid : null;
        return new AutomaticQuote(executableBid, Math.Max(ask, tickSize), sizeTicksOnBid, sizeTicksOnAsk);
    }
}
