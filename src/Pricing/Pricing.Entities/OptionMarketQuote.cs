namespace Pricing.Entities;

public readonly record struct OptionMarketQuote(
    double BidPrice,
    double AskPrice,
    double MarkImpliedVolatility,
    double BidAmount = double.NaN,
    double AskAmount = double.NaN,
    int BidVenue = QuotingVenues.Unknown,
    int AskVenue = QuotingVenues.Unknown)
{
    public static readonly OptionMarketQuote Missing = new(double.NaN, double.NaN, double.NaN);

    public double MidPrice => BidPrice > 0 && AskPrice > 0 ? (BidPrice + AskPrice) / 2 : double.NaN;

    public bool IsCrossed => AskPrice > 0 && BidPrice > AskPrice;

    public bool IsTwoWay => BidPrice > 0 && AskPrice > BidPrice;

    public double Spread => IsTwoWay ? AskPrice - BidPrice : double.PositiveInfinity;

    public bool IsQuoted => BidPrice > 0 || AskPrice > 0 || MarkImpliedVolatility > 0;

    public OptionMarketQuote BestWith(OptionMarketQuote other)
    {
        var (bidPrice, bidAmount, bidVenue) = BestSide(BidPrice, BidAmount, BidVenue, other.BidPrice, other.BidAmount, other.BidVenue, Math.Max);
        var (askPrice, askAmount, askVenue) = BestSide(AskPrice, AskAmount, AskVenue, other.AskPrice, other.AskAmount, other.AskVenue, Math.Min);
        return new OptionMarketQuote(
            bidPrice,
            askPrice,
            MarkImpliedVolatility > 0 ? MarkImpliedVolatility : other.MarkImpliedVolatility,
            bidAmount,
            askAmount,
            bidVenue,
            askVenue);
    }

    private static (double Price, double Amount, int Venue) BestSide(
        double price,
        double amount,
        int venue,
        double candidatePrice,
        double candidateAmount,
        int candidateVenue,
        Func<double, double, double> better)
    {
        if (!(candidatePrice > 0))
        {
            return (price, amount, venue);
        }

        if (!(price > 0))
        {
            return (candidatePrice, candidateAmount, candidateVenue);
        }

        if (price.CompareTo(candidatePrice) == 0)
        {
            return (price, AmountAtTheSamePrice(amount, candidateAmount), venue);
        }

        return better(price, candidatePrice).CompareTo(price) == 0 ? (price, amount, venue) : (candidatePrice, candidateAmount, candidateVenue);
    }

    private static double AmountAtTheSamePrice(double amount, double candidateAmount) =>
        (amount > 0, candidateAmount > 0) switch
        {
            (true, true) => amount + candidateAmount,
            (true, false) => amount,
            _ => candidateAmount,
        };
}
