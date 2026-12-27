using Gateway.OptionChainStreaming;
using Pricing.Contracts;

namespace Gateway.Tests;

public sealed class TraderBoardMeasuresTests
{
    [Fact]
    public void The_board_names_its_measures_in_the_order_the_desk_reads_them()
    {
        TraderBoardMeasures.Names.ShouldBe([
            "TheoreticalValue", "Delta", "Gamma", "Vega", "Theta", "Rho", "BidPrice", "AskPrice",
            "BidImpliedVolatility", "MidImpliedVolatility", "AskImpliedVolatility", "MarkImpliedVolatility",
            "TickSize", "BidAmount", "AskAmount", "ModelVolatility", "BidVenue", "AskVenue", "DeskFairValue", "DeskVolatility",
        ]);
        TraderBoardMeasures.IndexOf("Delta").ShouldBe(1);
        TraderBoardMeasures.IndexOf("Unknown").ShouldBe(-1);
        TraderBoardMeasures.DeskOnly.ShouldBe([18, 19]);
    }

    [Theory]
    [InlineData(1.0, 1.0, 0.25, false)]
    [InlineData(1.0, 1.125, 0.25, false)]
    [InlineData(1.0, 1.25, 0.25, true)]
    [InlineData(1.0, 0.5, 0.25, true)]
    [InlineData(double.NaN, double.NaN, 0.25, false)]
    [InlineData(double.NaN, 1.0, 0.25, true)]
    [InlineData(1.0, double.NaN, 0.25, true)]
    public void A_value_is_sent_again_once_it_moves_by_its_display_tolerance_or_appears_or_vanishes(double sent, double current, double tolerance, bool changed) =>
        TraderBoardMeasures.DisplayChanged(sent, current, tolerance).ShouldBe(changed);

    private static OptionTheoreticalValueColumns EachColumnHoldingItsOwnValue(double[]? deskFairValues, double[]? deskVolatilities) => new(
        [Guid.NewGuid()], [OptionRightCode.Call], [60_000],
        TheoreticalValues: [1], Deltas: [2], Gammas: [3], Vegas: [4], Thetas: [5], Rhos: [6],
        BidPrices: [7], AskPrices: [8], BidImpliedVolatilities: [9], MidImpliedVolatilities: [10], AskImpliedVolatilities: [11], MarkImpliedVolatilities: [12],
        TickSizes: [13], BidAmounts: [14], AskAmounts: [15], ModelVolatilities: [16], BidVenues: [17], AskVenues: [-1],
        deskFairValues, deskVolatilities);

    private static Dictionary<string, double> ShownFrom(OptionTheoreticalValueColumns values) =>
        TraderBoardMeasures.All.ToDictionary(measure => measure.Name, measure => measure.ColumnOf(values)[0]);

    [Fact]
    public void Each_measure_shows_the_value_it_is_named_after()
    {
        ShownFrom(EachColumnHoldingItsOwnValue([18], [19])).ShouldBe(new Dictionary<string, double>
        {
            ["TheoreticalValue"] = 1,
            ["Delta"] = 2,
            ["Gamma"] = 3,
            ["Vega"] = 4,
            ["Theta"] = 5,
            ["Rho"] = 6,
            ["BidPrice"] = 7,
            ["AskPrice"] = 8,
            ["BidImpliedVolatility"] = 9,
            ["MidImpliedVolatility"] = 10,
            ["AskImpliedVolatility"] = 11,
            ["MarkImpliedVolatility"] = 12,
            ["TickSize"] = 13,
            ["BidAmount"] = 14,
            ["AskAmount"] = 15,
            ["ModelVolatility"] = 16,
            ["BidVenue"] = 17,
            ["AskVenue"] = double.NaN,
            ["DeskFairValue"] = 18,
            ["DeskVolatility"] = 19,
        });
    }

    [Fact]
    public void Without_desk_marks_the_desk_fair_is_the_theoretical_value()
    {
        var shown = ShownFrom(EachColumnHoldingItsOwnValue(null, null));

        (shown["DeskFairValue"], shown["DeskVolatility"]).ShouldBe((shown["TheoreticalValue"], shown["ModelVolatility"]));
    }

    [Fact]
    public void Only_the_amounts_in_dollars_of_one_option_follow_its_tick()
    {
        const double finestTick = 0.0001;

        TraderBoardMeasures.All.Where(measure => measure.ToleranceAt(finestTick) < measure.DisplayTolerance).Select(measure => measure.Name).ShouldBe(
            ["TheoreticalValue", "Vega", "Theta", "Rho", "BidPrice", "AskPrice", "TickSize", "DeskFairValue"]);
    }

    [Fact]
    public void What_clients_never_see_and_what_venues_quote_are_told_by_name()
    {
        TraderBoardMeasures.DeskOnly.Select(index => TraderBoardMeasures.Names[index]).ShouldBe(["DeskFairValue", "DeskVolatility"]);
        TraderBoardMeasures.VenueQuotes.Select(index => TraderBoardMeasures.Names[index]).ShouldBe(
            ["BidPrice", "AskPrice", "BidImpliedVolatility", "MidImpliedVolatility", "AskImpliedVolatility", "MarkImpliedVolatility", "BidAmount", "AskAmount", "BidVenue", "AskVenue"]);
        TraderBoardMeasures.Names[TraderBoardMeasures.TickSizeMeasure].ShouldBe("TickSize");
    }
}
