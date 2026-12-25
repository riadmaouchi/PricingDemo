using Gateway.OptionChainStreaming;
using Microsoft.Extensions.Time.Testing;
using Pricing.Contracts;

namespace Gateway.Tests;

public sealed class TraderBoardDifferTests
{
    private static readonly TimeSpan SnapshotRefreshInterval = TimeSpan.FromSeconds(30);
    private static readonly Guid CallId = Guid.NewGuid();
    private static readonly Guid PutId = Guid.NewGuid();

    private readonly FakeTimeProvider timeProvider = new(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero));

    private static OptionChainTheoreticalValuesUpdate UpdateWith(
        long sequence, double callValue, double putValue, double strike = 60_000, double callBidVolatility = double.NaN, int callBidVenue = -1, double tickSize = 5) =>
        new(
            "BTC",
            new DateOnly(2026, 12, 25),
            sequence,
            DateTimeOffset.UnixEpoch.AddSeconds(sequence),
            60_000,
            DateTimeOffset.UnixEpoch.AddSeconds(sequence),
            1,
            false,
            false,
            OptionTheoreticalValueColumns.Of([
                new OptionTheoreticalValueLine(CallId, OptionRightCode.Call, strike, callValue, 0.52, 0.0001, 70, -90, 30,
                    double.NaN, double.NaN, callBidVolatility, double.NaN, double.NaN, double.NaN, tickSize, double.NaN, double.NaN, 0.5, callBidVenue, 3),
                new OptionTheoreticalValueLine(PutId, OptionRightCode.Put, strike, putValue, -0.48, 0.0001, 70, -85, -28,
                    double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, tickSize, double.NaN, double.NaN, 0.5),
            ]),
            0.55,
            60_100);

    [Fact]
    public void First_message_for_a_trader_is_a_snapshot_carrying_the_chain_composition()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);

        var message = differ.DescribeForTrader(UpdateWith(1, 3_000, 2_800).ToBoard(null));

        message.Kind.ShouldBe(TraderBoardMessageKind.Snapshot);
        message.Composition.ShouldNotBeNull().OptionIds.ShouldBe([CallId.ToString(), PutId.ToString()]);
        message.MeasureNamed("TheoreticalValue").ShouldBe([3_000.0, 2_800.0]);
    }

    [Fact]
    public void The_snapshot_names_the_venues_whose_codes_the_bid_and_ask_venue_measures_carry()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800, callBidVenue: 2).ToBoard(null);

        var snapshot = differ.DescribeForTrader(first);
        var delta = differ.DescribeForTrader(UpdateWith(2, 3_000, 2_800, callBidVenue: 0).ToBoard(first.Composition));

        snapshot.VenueNames.ShouldBe(["deribit", "binance", "bybit", "okx", "alpaca"]);
        snapshot.MeasureNamed("BidVenue")[0].ShouldBe(2);
        double.IsNaN(snapshot.MeasureNamed("BidVenue")[1]).ShouldBeTrue();
        snapshot.MeasureNamed("AskVenue")[0].ShouldBe(3);
        delta.VenueNames.ShouldBeNull();
        delta.ChangedOptionIndices.ShouldBe([0]);
        delta.MeasureNamed("BidVenue").ShouldBe([0.0]);
    }

    [Fact]
    public void Delta_carries_only_options_whose_displayed_value_changed()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800).ToBoard(null);
        differ.DescribeForTrader(first);

        var delta = differ.DescribeForTrader(UpdateWith(2, 3_000.004, 2_790).ToBoard(first.Composition));

        delta.Kind.ShouldBe(TraderBoardMessageKind.Delta);
        delta.BaseSequence.ShouldBe(1);
        delta.Sequence.ShouldBe(2);
        delta.Composition.ShouldBeNull();
        delta.ChangedOptionIndices.ShouldBe([1]);
        delta.MeasureNamed("TheoreticalValue").ShouldBe([2_790.0]);
    }

    [Theory]
    [InlineData(true, 0.001, 0.0005)]
    [InlineData(true, 0.05, 0.005)]
    [InlineData(true, 0.0, 0.005)]
    [InlineData(true, double.NaN, 0.005)]
    [InlineData(false, 0.00001, 0.005)]
    public void A_priced_measure_is_sent_again_once_it_moves_half_a_tick_and_any_other_at_its_display_precision(bool followsTheTick, double tickSize, double tolerance) =>
        new TraderBoardMeasure("Measure", 0.005, _ => [], followsTheTick).ToleranceAt(tickSize).ShouldBe(tolerance);

    [Fact]
    public void Each_delta_names_only_its_own_changes_never_those_of_the_delta_before()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800).ToBoard(null);
        differ.DescribeForTrader(first);

        var putMoved = differ.DescribeForTrader(UpdateWith(2, 3_000, 2_790).ToBoard(first.Composition));
        var callMoved = differ.DescribeForTrader(UpdateWith(3, 3_010, 2_790).ToBoard(first.Composition));

        putMoved.ChangedOptionIndices.ShouldBe([1]);
        callMoved.ChangedOptionIndices.ShouldBe([0]);
        callMoved.MeasureNamed("TheoreticalValue").ShouldBe([3_010.0]);
    }

    [Fact]
    public void Sub_tolerance_moves_accumulate_against_what_was_sent_so_the_display_never_drifts()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800).ToBoard(null);
        differ.DescribeForTrader(first);

        var almost = differ.DescribeForTrader(UpdateWith(2, 3_000.004, 2_800).ToBoard(first.Composition));
        var crossed = differ.DescribeForTrader(UpdateWith(3, 3_000.008, 2_800).ToBoard(first.Composition));

        almost.ChangedOptionIndices.ShouldBeEmpty();
        crossed.ChangedOptionIndices.ShouldBe([0]);
        crossed.BaseSequence.ShouldBe(2);
    }

    [Fact]
    public void Snapshot_is_sent_again_once_the_refresh_interval_elapsed()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800).ToBoard(null);
        differ.DescribeForTrader(first);

        timeProvider.Advance(SnapshotRefreshInterval);

        differ.DescribeForTrader(UpdateWith(2, 3_000, 2_800).ToBoard(first.Composition)).Kind.ShouldBe(TraderBoardMessageKind.Snapshot);
    }

    [Fact]
    public void Composition_change_forces_a_snapshot()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800).ToBoard(null);
        differ.DescribeForTrader(first);

        var relisted = UpdateWith(2, 3_000, 2_800, strike: 65_000).ToBoard(first.Composition);

        relisted.Composition.ShouldNotBeSameAs(first.Composition);
        differ.DescribeForTrader(relisted).Kind.ShouldBe(TraderBoardMessageKind.Snapshot);
    }

    [Fact]
    public void Unchanged_composition_is_reused_across_boards()
    {
        var first = UpdateWith(1, 3_000, 2_800).ToBoard(null);

        UpdateWith(2, 3_100, 2_700).ToBoard(first.Composition).Composition.ShouldBeSameAs(first.Composition);
    }

    [Theory]
    [InlineData(0.00004, false)]
    [InlineData(0.00006, true)]
    public void Greek_changes_follow_the_four_decimal_display_precision(double deltaMove, bool expectedChange)
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800).ToBoard(null);
        differ.DescribeForTrader(first);
        var moved = UpdateWith(2, 3_000, 2_800);
        moved = moved with { Values = OptionTheoreticalValueColumns.Of([moved.Values.LineAt(0) with { Delta = moved.Values.LineAt(0).Delta + deltaMove }, moved.Values.LineAt(1)]) };

        var delta = differ.DescribeForTrader(moved.ToBoard(first.Composition));

        delta.ChangedOptionIndices.Length.ShouldBe(expectedChange ? 1 : 0);
    }

    [Fact]
    public void Snapshot_names_every_measure_so_the_desk_never_depends_on_their_order()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);

        var snapshot = differ.DescribeForTrader(UpdateWith(1, 3_000, 2_800).ToBoard(null));

        snapshot.MeasureNames.ShouldBe(TraderBoardMeasures.Names);
        snapshot.MeasureNames.ShouldNotBeNull().ShouldContain("MidImpliedVolatility");
        snapshot.MeasureNamed("Rho").ShouldBe([30.0, -28.0]);
        snapshot.ModelVolatility.ShouldBe(0.55);
        snapshot.Forward.ShouldBe(60_100);
    }

    [Fact]
    public void A_move_of_the_implied_volatility_alone_is_sent_to_the_trader()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800, callBidVolatility: 0.5000).ToBoard(null);
        differ.DescribeForTrader(first);

        var delta = differ.DescribeForTrader(UpdateWith(2, 3_000, 2_800, callBidVolatility: 0.5010).ToBoard(first.Composition));

        delta.ChangedOptionIndices.ShouldBe([0]);
        delta.MeasureNamed("BidImpliedVolatility").ShouldBe([0.5010]);
        delta.MeasureNames.ShouldBeNull();
    }

    [Fact]
    public void A_measure_the_market_never_provided_does_not_wake_the_trader_up()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 3_000, 2_800).ToBoard(null);
        differ.DescribeForTrader(first);

        var delta = differ.DescribeForTrader(UpdateWith(2, 3_000, 2_800).ToBoard(first.Composition));

        delta.ChangedOptionIndices.ShouldBeEmpty();
    }

    [Fact]
    public void A_market_quote_appearing_or_disappearing_is_sent()
    {
        TraderBoardMeasures.DisplayChanged(double.NaN, 0.5, TraderBoardMeasures.VolatilityDisplayTolerance).ShouldBeTrue();
        TraderBoardMeasures.DisplayChanged(0.5, double.NaN, TraderBoardMeasures.VolatilityDisplayTolerance).ShouldBeTrue();
        TraderBoardMeasures.DisplayChanged(double.NaN, double.NaN, TraderBoardMeasures.VolatilityDisplayTolerance).ShouldBeFalse();
    }

    [Fact]
    public void A_sub_cent_move_of_an_option_ticking_in_ten_thousandths_reaches_the_trader()
    {
        var differ = new TraderBoardDiffer(timeProvider, SnapshotRefreshInterval);
        var first = UpdateWith(1, 0.0012, 0.0030, strike: 0.175, tickSize: 0.0001).ToBoard(null);
        differ.DescribeForTrader(first);

        var delta = differ.DescribeForTrader(UpdateWith(2, 0.0013, 0.00304, strike: 0.175, tickSize: 0.0001).ToBoard(first.Composition));

        delta.ChangedOptionIndices.ShouldBe([0]);
        delta.MeasureNamed("TheoreticalValue").ShouldBe([0.0013]);
    }

    [Theory]
    [InlineData(5, 0.005)]
    [InlineData(0.0001, 0.00005)]
    [InlineData(double.NaN, 0.005)]
    [InlineData(0, 0.005)]
    public void A_price_is_sent_again_once_it_moves_half_a_tick_and_never_later_than_half_a_cent(double tickSize, double tolerance)
    {
        TraderBoardMeasures.All[TraderBoardMeasures.IndexOf("BidPrice")].ToleranceAt(tickSize).ShouldBe(tolerance);
        TraderBoardMeasures.All[TraderBoardMeasures.IndexOf("Delta")].ToleranceAt(tickSize).ShouldBe(0.00005);
    }
}
