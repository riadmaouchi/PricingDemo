using System.Reflection;
using Gateway.Authentication;
using Gateway.OptionChainStreaming;
using Microsoft.AspNetCore.Authorization;
using Pricing.Contracts;

namespace Gateway.Tests;

public sealed class DeskPricingVisibilityTests
{
    private static OptionChainBoard BoardWithDeskFair(double callFair, double callDeskVolatility) =>
        new OptionChainTheoreticalValuesUpdate(
            "BTC",
            new DateOnly(2026, 12, 25),
            4,
            DateTimeOffset.UnixEpoch,
            60_000,
            DateTimeOffset.UnixEpoch,
            1,
            false,
            false,
            OptionTheoreticalValueColumns.Of([
                new OptionTheoreticalValueLine(Guid.NewGuid(), OptionRightCode.Call, 60_000, 3_000, 0.5, 0.0001, 70, -90, 30,
                    double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 5, double.NaN, double.NaN, 0.5, DeskFairValue: callFair, DeskVolatility: callDeskVolatility),
                new OptionTheoreticalValueLine(Guid.NewGuid(), OptionRightCode.Put, 60_000, 2_800, -0.5, 0.0001, 70, -90, -30,
                    double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 5, double.NaN, double.NaN, 0.5),
            ]),
            0.5,
            60_100).ToBoard(null);

    [Fact]
    public void A_trader_board_carries_the_desk_fair_and_volatility_and_a_line_without_marks_falls_back_on_the_market()
    {
        var board = BoardWithDeskFair(3_120, 0.52);

        board.Measures[TraderBoardMeasures.IndexOf("DeskFairValue")].ShouldBe([3_120, 2_800]);
        board.Measures[TraderBoardMeasures.IndexOf("DeskVolatility")].ShouldBe([0.52, 0.5]);
    }

    [Fact]
    public void A_client_board_never_carries_the_desk_fair_and_keeps_everything_else()
    {
        var board = BoardWithDeskFair(3_120, 0.52);
        var view = new ClientBoardView(showsVenueQuotes: true);

        var hidden = view.ForClients(board);
        var again = view.ForClients(board);

        foreach (var measure in TraderBoardMeasures.DeskOnly)
        {
            hidden.Measures[measure].ShouldAllBe(value => double.IsNaN(value));
        }

        hidden.Measures[TraderBoardMeasures.IndexOf("TheoreticalValue")].ShouldBe(board.Measures[TraderBoardMeasures.IndexOf("TheoreticalValue")]);
        board.Measures[TraderBoardMeasures.IndexOf("DeskFairValue")][0].ShouldBe(3_120);
        again.Measures[TraderBoardMeasures.DeskOnly[0]].ShouldBeSameAs(hidden.Measures[TraderBoardMeasures.DeskOnly[0]]);
        TraderBoardMeasures.DeskOnly.ShouldBe([TraderBoardMeasures.IndexOf("DeskFairValue"), TraderBoardMeasures.IndexOf("DeskVolatility")]);
    }

    [Fact]
    public void A_client_board_shows_the_venue_quotes_only_to_a_client_with_a_redistribution_licence()
    {
        var board = BoardWithDeskFair(3_120, 0.52);
        var bidPrice = TraderBoardMeasures.IndexOf("BidPrice");
        var theoreticalValue = TraderBoardMeasures.IndexOf("TheoreticalValue");

        var licensed = new ClientBoardView(showsVenueQuotes: true).ForClients(board);
        var unlicensed = new ClientBoardView(showsVenueQuotes: false).ForClients(board);

        licensed.Measures[bidPrice].ShouldBeSameAs(board.Measures[bidPrice]);
        foreach (var measure in TraderBoardMeasures.VenueQuotes)
        {
            unlicensed.Measures[measure].ShouldAllBe(value => double.IsNaN(value));
            unlicensed.Measures[measure].ShouldNotBeSameAs(board.Measures[measure]);
        }

        unlicensed.Measures[theoreticalValue].ShouldBe(board.Measures[theoreticalValue]);
    }

    [Theory]
    [InlineData(nameof(OptionChainHub.DescribeDeskVolatilityMarks))]
    [InlineData(nameof(OptionChainHub.DescribeHeldDeskMarks))]
    [InlineData(nameof(OptionChainHub.ChangeDeskVolatilityMarks))]
    public void Only_a_trader_reads_or_changes_the_desk_marks(string method) =>
        typeof(OptionChainHub).GetMethod(method)!.GetCustomAttribute<AuthorizeAttribute>().ShouldNotBeNull().Policy.ShouldBe(DeskRoles.TraderPolicy);

    [Fact]
    public void Desk_marks_reach_the_desk_with_their_history_and_the_outcome_of_a_change()
    {
        var view = new DeskVolatilityMarksView(new DateOnly(2027, 3, 26), 2, -1, 2, [new DeskVolatilityMarksRevision(2, 2, -1, "alice", DateTimeOffset.UnixEpoch.AddSeconds(5))]);

        var message = DeskVolatilityMarksChangeMessage.Of(new DeskVolatilityMarksChange(false, IDeskVolatilityMarksGrain.VersionConflict, view));

        (message.IsAccepted, message.Rejection).ShouldBe((false, IDeskVolatilityMarksGrain.VersionConflict));
        (message.Marks.ExpiryDate, message.Marks.AtTheMoneyShift, message.Marks.SkewShift, message.Marks.Version).ShouldBe(("2027-03-26", 2.0, -1.0, 2L));
        message.Marks.Revisions.ShouldHaveSingleItem().ShouldBe(new DeskVolatilityMarksRevisionMessage(2, 2, -1, "alice", 5_000, null));
    }
}
