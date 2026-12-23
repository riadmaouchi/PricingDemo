using System.Runtime.CompilerServices;
using Gateway.DeskModelContext;
using Gateway.OptionChainStreaming;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Pricing.Contracts;
using Quoting.Contracts;

namespace Gateway.Tests.DeskModelContext;

public sealed class DeskReadingToolsTests
{
    private static OptionTheoreticalValueLine Line(OptionRightCode right, double strike, double value, double delta) =>
        new(Guid.NewGuid(), right, strike, value, delta, 0.0001, 70, -90, 30,
            double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 5, double.NaN, double.NaN, 0.5);

    private static OptionChainBoard ChainAroundForward(double forward) => UpdateAroundForward(forward).ToBoard(null);

    private static OptionChainTheoreticalValuesUpdate UpdateAroundForward(double forward) =>
        new(
            "BTC",
            new DateOnly(2026, 12, 25),
            7,
            DateTimeOffset.UnixEpoch.AddSeconds(7),
            60_000,
            DateTimeOffset.UnixEpoch.AddSeconds(7),
            1,
            false,
            false,
            OptionTheoreticalValueColumns.Of([
                Line(OptionRightCode.Call, 50_000, 10_500, 0.9), Line(OptionRightCode.Put, 50_000, 400, -0.1),
                Line(OptionRightCode.Call, 60_000, 3_000, 0.52), Line(OptionRightCode.Put, 60_000, 2_800, -0.48),
                Line(OptionRightCode.Call, 65_000, 1_200, 0.3), Line(OptionRightCode.Put, 65_000, 6_100, -0.7),
                Line(OptionRightCode.Call, 80_000, 150, 0.05),
            ]),
            0.55,
            forward);

    [Fact]
    public void The_reading_keeps_the_strikes_closest_to_the_forward_in_strike_order()
    {
        var reading = DeskReadingTools.ReadingOf(ChainAroundForward(62_000), strikeCount: 2);

        reading.StrikesAroundTheForward.Select(line => line.Strike).ShouldBe([60_000.0, 65_000.0]);
        (reading.UnderlyingSymbol, reading.ExpiryDate, reading.ListedOptions, reading.Forward).ShouldBe(("BTC", "2026-12-25", 7, 62_000.0));
    }

    [Fact]
    public void Each_strike_pairs_the_call_and_the_put_measures_and_leaves_out_what_is_not_quoted()
    {
        var reading = DeskReadingTools.ReadingOf(ChainAroundForward(60_000), strikeCount: 1);

        var atTheMoney = reading.StrikesAroundTheForward.ShouldHaveSingleItem();
        atTheMoney.Call["TheoreticalValue"].ShouldBe(3_000);
        atTheMoney.Call["Delta"].ShouldBe(0.52);
        atTheMoney.Put["TheoreticalValue"].ShouldBe(2_800);
        atTheMoney.Call.Values.ShouldAllBe(value => double.IsFinite(value));
        atTheMoney.Call.ContainsKey("BidPrice").ShouldBeFalse();
        atTheMoney.Call.ContainsKey("TickSize").ShouldBeTrue();
    }

    [Fact]
    public void A_strike_listed_with_a_call_only_has_no_put_measures()
    {
        var reading = DeskReadingTools.ReadingOf(ChainAroundForward(80_000), strikeCount: 1);

        var farOutOfTheMoney = reading.StrikesAroundTheForward.ShouldHaveSingleItem();
        farOutOfTheMoney.Call["TheoreticalValue"].ShouldBe(150);
        farOutOfTheMoney.Put.ShouldBeEmpty();
    }

    private static (DeskReadingTools Tools, IUnderlyingGrain Underlying) ToolsOverOneUnderlying()
    {
        var underlying = Substitute.For<IUnderlyingGrain>();
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IUnderlyingGrain>("BTC").Returns(underlying);
        return (new DeskReadingTools(null!, Substitute.For<IUnderlyingVenues>(), grains, TestClock.Current), underlying);
    }

    [Fact]
    public async Task The_surface_of_an_underlying_is_read_from_its_grain_whatever_the_case_of_its_symbol()
    {
        var (tools, underlying) = ToolsOverOneUnderlying();
        var reading = new VolatilitySurfaceReading(DateTimeOffset.UnixEpoch, 3, 2, 0, [new VolatilityModelReading("eSSVI", 0.02, 0.01, 0.2, 0)], [new SurfaceSliceReading(0.1, 0.5, -0.3, 0.2)]);
        underlying.DescribeVolatilitySurfaceAsync().Returns(reading);

        (await tools.DescribeVolatilitySurfaceAsync("btc")).ShouldBe(reading);
    }

    [Fact]
    public async Task Without_a_surface_yet_the_tools_say_so_instead_of_answering_nothing()
    {
        var (tools, underlying) = ToolsOverOneUnderlying();
        underlying.DescribeVolatilitySurfaceAsync().Returns((VolatilitySurfaceReading?)null);
        underlying.VolatilitiesOnTheSurfaceAsync(Arg.Any<DateOnly>(), Arg.Any<double[]>()).Returns([]);

        (await Should.ThrowAsync<InvalidOperationException>(() => tools.DescribeVolatilitySurfaceAsync("BTC"))).Message.ShouldContain("BTC");
        await Should.ThrowAsync<InvalidOperationException>(() => tools.SurfaceVolatilityAtAsync("BTC", "2027-01-29", [1.0]));
    }

    [Fact]
    public async Task Surface_volatilities_are_asked_for_the_parsed_expiry_and_a_badly_formatted_date_is_refused()
    {
        var (tools, underlying) = ToolsOverOneUnderlying();
        SurfaceVolatilityPoint[] points = [new(0.9, 0.55), new(1, 0.5)];
        underlying.VolatilitiesOnTheSurfaceAsync(new DateOnly(2027, 1, 29), Arg.Is<double[]>(ratios => ratios.SequenceEqual(new[] { 0.9, 1.0 }))).Returns(points);

        (await tools.SurfaceVolatilityAtAsync("BTC", "2027-01-29", [0.9, 1.0])).ShouldBe(points);
        (await Should.ThrowAsync<ArgumentException>(() => tools.SurfaceVolatilityAtAsync("BTC", "29/01/2027", [1.0]))).ParamName.ShouldBe("expiryDate");
    }

    [Fact]
    public async Task An_unlisted_option_is_valued_by_its_underlying_for_the_parsed_terms_and_bad_terms_are_refused()
    {
        var (tools, underlying) = ToolsOverOneUnderlying();
        var reading = new UnlistedOptionReading(new DateOnly(2027, 3, 26), 70_000, OptionRightCode.Put, null, 9_500);
        underlying.ValueUnlistedOptionAsync(new DateOnly(2027, 3, 26), 70_000, OptionRightCode.Put).Returns(reading);

        (await tools.ValueUnlistedOptionAsync("btc", "2027-03-26", 70_000, "put")).ShouldBe(reading);
        (await Should.ThrowAsync<ArgumentException>(() => tools.ValueUnlistedOptionAsync("BTC", "2027-03-26", 70_000, "straddle"))).ParamName.ShouldBe("right");
        (await Should.ThrowAsync<ArgumentException>(() => tools.ValueUnlistedOptionAsync("BTC", "2027-03-26", 70_000, "7"))).ParamName.ShouldBe("right");
        (await Should.ThrowAsync<ArgumentException>(() => tools.ValueUnlistedOptionAsync("BTC", "26/03/2027", 70_000, "Call"))).ParamName.ShouldBe("expiryDate");
    }

    [Fact]
    public async Task The_forward_curve_is_read_from_the_underlying_and_an_empty_one_is_explained()
    {
        var (tools, underlying) = ToolsOverOneUnderlying();
        ForwardCurvePoint[] curve = [new(new DateOnly(2026, 12, 25), 0.06, 0.05, 60_180, 2, 1)];
        underlying.DescribeForwardCurveAsync().Returns(curve, Array.Empty<ForwardCurvePoint>());

        (await tools.DescribeForwardCurveAsync("btc")).ShouldBe(curve);
        (await Should.ThrowAsync<InvalidOperationException>(() => tools.DescribeForwardCurveAsync("BTC"))).Message.ShouldContain("BTC");
    }

    private sealed class OneUpdateThenSilence(OptionChainTheoreticalValuesUpdate update) : IOptionChainUpstream
    {
        public List<string> Watched { get; } = [];

        public async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(string optionChainKey, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Watched.Add(optionChainKey);
            yield return update;
            await Task.Delay(Timeout.InfiniteTimeSpan, TestClock.Current, cancellationToken);
        }
    }

    private static OptionChainFeeds FeedsOver(IOptionChainUpstream upstream) =>
        new(upstream, Options.Create(new OptionChainFeedsOptions()), TestClock.Current, NullLogger<OptionChainFeeds>.Instance);

    [Fact]
    public async Task The_chain_is_read_from_the_first_board_of_its_feed_for_the_upper_case_key_of_the_expiry()
    {
        var upstream = new OneUpdateThenSilence(UpdateAroundForward(62_000));
        var tools = new DeskReadingTools(FeedsOver(upstream), Substitute.For<IUnderlyingVenues>(), Substitute.For<IGrainFactory>(), TestClock.Current);

        var reading = await tools.DescribeOptionChainAsync("btc", "2026-12-25", strikes: 2, TestContext.Current.CancellationToken);

        reading.StrikesAroundTheForward.Select(line => line.Strike).ShouldBe([60_000.0, 65_000.0]);
        upstream.Watched.ShouldContain("BTC|2026-12-25");
    }

    [Fact]
    public async Task A_reader_waiting_for_the_next_board_stops_when_its_wait_is_cancelled()
    {
        var feeds = FeedsOver(new OneUpdateThenSilence(UpdateAroundForward(62_000)));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await using var boards = feeds.SubscribeAsync("BTC|2026-12-25", stop.Token).GetAsyncEnumerator(stop.Token);

        (await boards.MoveNextAsync()).ShouldBeTrue();
        var next = boards.MoveNextAsync().AsTask();
        stop.Cancel();

        (await Should.ThrowAsync<OperationCanceledException>(next)).CancellationToken.ShouldBe(stop.Token);
    }

    [Fact]
    public async Task The_desk_quoting_counts_the_requests_of_the_first_blotter_view_by_status()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        desk.DescribeDeskAsync().Returns(new DeskQuotingStatus(true, DateTimeOffset.UnixEpoch, "trader", "Venue outage", [new DeskUnderlyingExposure("BTC", -90_000m, -180m)], -180m));
        desk.WatchAsync(Arg.Any<CancellationToken>()).Returns(BlotterViews([ViewWithStatus("Streaming"), ViewWithStatus("Streaming"), ViewWithStatus("Pulled"), ViewWithStatus("Traded")]));
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).Returns(desk);
        var tools = new DeskReadingTools(null!, Substitute.For<IUnderlyingVenues>(), grains, TestClock.Current);

        var reading = await tools.DescribeDeskQuotingAsync(TestContext.Current.CancellationToken);

        (reading.IsHalted, reading.HaltedBy, reading.HaltReason, reading.StreamingRequests, reading.PulledRequests, reading.SettledRequests).ShouldBe((true, "trader", "Venue outage", 2, 1, 1));
        reading.Exposure.ShouldBe([new DeskUnderlyingExposure("BTC", -90_000m, -180m)]);
        reading.NetVegaPerVolatilityPoint.ShouldBe(-180m);
    }

    [Fact]
    public async Task A_desk_that_never_traded_reads_no_exposure_and_counts_only_the_requests_still_streaming_as_streaming()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        desk.DescribeDeskAsync().Returns(new DeskQuotingStatus(false, null, null, null));
        desk.WatchAsync(Arg.Any<CancellationToken>()).Returns(BlotterViews([ViewWithStatus("Streaming"), ViewWithStatus("Streaming"), ViewWithStatus("Streaming"), ViewWithStatus("Expired")]));
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).Returns(desk);
        var tools = new DeskReadingTools(null!, Substitute.For<IUnderlyingVenues>(), grains, TestClock.Current);

        var reading = await tools.DescribeDeskQuotingAsync(TestContext.Current.CancellationToken);

        (reading.IsHalted, reading.StreamingRequests, reading.PulledRequests, reading.SettledRequests).ShouldBe((false, 3, 0, 1));
        reading.Exposure.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_agent_reads_the_hedge_orders_the_desk_works_newest_first_without_unknown_ones()
    {
        var desk = Substitute.For<IQuoteBlotterGrain>();
        var working = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        desk.DescribeHedgeOrdersAsync().Returns([working, unknown]);
        var grains = Substitute.For<IGrainFactory>();
        grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).Returns(desk);
        var startsAt = TestClock.Current.GetUtcNow();
        var terms = new HedgeOrderTerms("BTC", "Sell", 2m, "Twap", startsAt, startsAt.AddHours(1), 49_000m, "alice");
        var workingOrder = Substitute.For<IHedgeOrderGrain>();
        workingOrder.DescribeAsync().Returns(new HedgeOrderView(working, terms, "Working", 0.5m, 50_010m, 50_000m, 50_005m, [], null, "RecordedMarket", ["Pause", "Cancel"]));
        grains.GetGrain<IHedgeOrderGrain>(working).Returns(workingOrder);
        var unknownOrder = Substitute.For<IHedgeOrderGrain>();
        unknownOrder.DescribeAsync().Returns(new HedgeOrderView(unknown, null, "Working", 0m, null, null, null, [], null));
        grains.GetGrain<IHedgeOrderGrain>(unknown).Returns(unknownOrder);
        var tools = new DeskReadingTools(null!, Substitute.For<IUnderlyingVenues>(), grains, TestClock.Current);

        var readings = await tools.DescribeHedgeOrdersAsync();

        var reading = readings.ShouldHaveSingleItem();
        reading.ShouldBe(new HedgeOrderReading(working, "BTC", "Sell", 2m, "Twap", startsAt, startsAt.AddHours(1), 49_000m, "Working", 0.5m, 50_010m, 50_000m, 50_005m, "RecordedMarket", reading.AllowedActions));
        reading.AllowedActions.ShouldBe(["Pause", "Cancel"]);
    }

    private static async IAsyncEnumerable<IReadOnlyList<QuoteStreamView>> BlotterViews(IReadOnlyList<QuoteStreamView> first)
    {
        await Task.Yield();
        yield return first;
        yield return [];
    }

    private static QuoteStreamView ViewWithStatus(string status) =>
        new(Guid.NewGuid(), "client-1", Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, "Call", 10m, status, "Automatic", 2, 0,
            3_590m, 3_615m, 1, null, 3_601.3, 5m, DateTimeOffset.UnixEpoch.AddMinutes(2), null, null, 2, 1, 3_600m, null, null, [], "Option", []);
}
