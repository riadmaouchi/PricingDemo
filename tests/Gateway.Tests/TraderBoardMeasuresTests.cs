using Gateway.OptionChainStreaming;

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
}
