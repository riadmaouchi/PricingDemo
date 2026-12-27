namespace Pricing.Entities;

public readonly record struct CrossedMarket(double BuyPrice, double SellPrice, int BuyVenue, int SellVenue, double Amount, double FeesInDollars)
{
    public double NetInDollars => SellPrice - BuyPrice - FeesInDollars;

    public static CrossedMarket? Of(OptionMarketQuote quote, double spot, Func<int, VenueTakerFee> takerFeeOf)
    {
        if (!quote.IsCrossed || !(spot > 0))
        {
            return null;
        }

        var fees = takerFeeOf(quote.AskVenue).InDollars(spot, quote.AskPrice) + takerFeeOf(quote.BidVenue).InDollars(spot, quote.BidPrice);
        return new CrossedMarket(quote.AskPrice, quote.BidPrice, quote.AskVenue, quote.BidVenue, double.MinNumber(ShownOrUnknown(quote.BidAmount), ShownOrUnknown(quote.AskAmount)), fees);
    }

    private static double ShownOrUnknown(double amount) => amount > 0 ? amount : double.NaN;
}
