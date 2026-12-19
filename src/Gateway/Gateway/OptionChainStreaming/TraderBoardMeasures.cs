using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public sealed record TraderBoardMeasure(string Name, double DisplayTolerance, Func<OptionTheoreticalValueColumns, double[]> ColumnOf, bool FollowsTheTick = false)
{
    public double ToleranceAt(double tickSize) =>
        FollowsTheTick && double.IsFinite(tickSize) && tickSize > 0 ? Math.Min(DisplayTolerance, tickSize / 2) : DisplayTolerance;
}

public static class TraderBoardMeasures
{
    private const double PriceDisplayTolerance = 0.005;
    private const double AmountDisplayTolerance = 0.05;
    private const double GreekDisplayTolerance = 0.00005;
    public const double VolatilityDisplayTolerance = 0.00005;
    private const double VenueDisplayTolerance = 0.5;

    private static double[] VenueMeasuresOf(int[] venues) => [.. venues.Select(venue => venue >= 0 ? venue : double.NaN)];

    public static readonly TraderBoardMeasure[] All =
    [
        new("TheoreticalValue", PriceDisplayTolerance, values => values.TheoreticalValues, FollowsTheTick: true),
        new("Delta", GreekDisplayTolerance, values => values.Deltas),
        new("Gamma", GreekDisplayTolerance, values => values.Gammas),
        new("Vega", PriceDisplayTolerance, values => values.Vegas, FollowsTheTick: true),
        new("Theta", PriceDisplayTolerance, values => values.Thetas, FollowsTheTick: true),
        new("Rho", PriceDisplayTolerance, values => values.Rhos, FollowsTheTick: true),
        new("BidPrice", PriceDisplayTolerance, values => values.BidPrices, FollowsTheTick: true),
        new("AskPrice", PriceDisplayTolerance, values => values.AskPrices, FollowsTheTick: true),
        new("BidImpliedVolatility", VolatilityDisplayTolerance, values => values.BidImpliedVolatilities),
        new("MidImpliedVolatility", VolatilityDisplayTolerance, values => values.MidImpliedVolatilities),
        new("AskImpliedVolatility", VolatilityDisplayTolerance, values => values.AskImpliedVolatilities),
        new("MarkImpliedVolatility", VolatilityDisplayTolerance, values => values.MarkImpliedVolatilities),
        new("TickSize", PriceDisplayTolerance, values => values.TickSizes, FollowsTheTick: true),
        new("BidAmount", AmountDisplayTolerance, values => values.BidAmounts),
        new("AskAmount", AmountDisplayTolerance, values => values.AskAmounts),
        new("ModelVolatility", VolatilityDisplayTolerance, values => values.ModelVolatilities),
        new("BidVenue", VenueDisplayTolerance, values => VenueMeasuresOf(values.BidVenues)),
        new("AskVenue", VenueDisplayTolerance, values => VenueMeasuresOf(values.AskVenues)),
        new("DeskFairValue", PriceDisplayTolerance, values => values.DeskFairValues ?? values.TheoreticalValues, FollowsTheTick: true),
        new("DeskVolatility", VolatilityDisplayTolerance, values => values.DeskVolatilities ?? values.ModelVolatilities),
    ];

    public static readonly string[] VenueNames = OptionMarketVenues.Names;

    public static readonly string[] Names = [.. All.Select(measure => measure.Name)];

    public static int IndexOf(string name) => Array.IndexOf(Names, name);

    public static readonly int[] DeskOnly = [IndexOf("DeskFairValue"), IndexOf("DeskVolatility")];

    public static readonly int[] VenueQuotes =
    [
        IndexOf("BidPrice"),
        IndexOf("AskPrice"),
        IndexOf("BidImpliedVolatility"),
        IndexOf("MidImpliedVolatility"),
        IndexOf("AskImpliedVolatility"),
        IndexOf("MarkImpliedVolatility"),
        IndexOf("BidAmount"),
        IndexOf("AskAmount"),
        IndexOf("BidVenue"),
        IndexOf("AskVenue"),
    ];

    public static readonly int TickSizeMeasure = IndexOf("TickSize");

    public static bool DisplayChanged(double sent, double current, double tolerance) =>
        double.IsNaN(sent) ? !double.IsNaN(current) : double.IsNaN(current) || Math.Abs(current - sent) >= tolerance;
}
