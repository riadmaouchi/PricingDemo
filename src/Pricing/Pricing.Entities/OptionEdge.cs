namespace Pricing.Entities;

public readonly record struct OptionEdge(EdgeAction Action, double Price, double Amount, double InDollars, double InTicks)
{
    public static OptionEdge? BestOf(OptionMarketQuote quote, double fairValue, double tickSize)
    {
        if (!(fairValue > 0) || !(tickSize > 0) || (quote.BidPrice > 0 && quote.AskPrice > 0 && !quote.IsTwoWay))
        {
            return null;
        }

        var buying = quote.AskPrice > 0 ? fairValue - quote.AskPrice : double.NegativeInfinity;
        var selling = quote.BidPrice > 0 ? quote.BidPrice - fairValue : double.NegativeInfinity;
        return Math.Max(buying, selling) switch
        {
            double.NegativeInfinity => null,
            _ when buying >= selling => new OptionEdge(EdgeAction.Buy, quote.AskPrice, quote.AskAmount, buying, buying / tickSize),
            _ => new OptionEdge(EdgeAction.Sell, quote.BidPrice, quote.BidAmount, selling, selling / tickSize),
        };
    }

    public bool ReachesThreshold(double thresholdInTicks) => InDollars > 0 && InTicks >= thresholdInTicks;
}
