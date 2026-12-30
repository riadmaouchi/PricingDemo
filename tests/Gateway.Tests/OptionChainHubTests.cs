using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using Gateway.Authentication;
using Gateway.OptionChainStreaming;
using Gateway.PricingSheets;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Pricing.Contracts;

namespace Gateway.Tests;

public sealed class OptionChainHubTests
{
    private static readonly OptionChainTheoreticalValuesUpdate UpdateWithDeskFair = new(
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
                double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 5, double.NaN, double.NaN, 0.5, DeskFairValue: 3_120, DeskVolatility: 0.52),
        ]),
        0.5,
        60_100);

    private readonly IUnderlyingVenues venues = Substitute.For<IUnderlyingVenues>();
    private readonly IChainPricingInputs pricingInputs = Substitute.For<IChainPricingInputs>();
    private readonly IDeskVolatilityMarks deskMarks = Substitute.For<IDeskVolatilityMarks>();
    private readonly TraderStreamingMetrics metrics = new(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

    private static OptionChainFeeds FeedsOver(IOptionChainUpstream upstream) =>
        new(upstream, Options.Create(new OptionChainFeedsOptions()), TestClock.Current, NullLogger<OptionChainFeeds>.Instance);

    private static HubCallerContext SignedInWith(params string[] deskRoles)
    {
        var context = Substitute.For<HubCallerContext>();
        Claim[] claims = [new("sub", "user-1"), new("preferred_username", "alice"), .. deskRoles.Select(role => new Claim(DeskRoles.ClaimType, role))];
        context.User.Returns(new ClaimsPrincipal(new ClaimsIdentity(claims, "cookie")));
        return context;
    }

    private ClientOptionChainHub ClientHub(HubCallerContext context, bool showsVenueQuotes = true) =>
        new(FeedsOver(new OneUpdateThenSilence(UpdateWithDeskFair)), venues, TestClock.Current, metrics, Options.Create(new ClientSiteOptions { ShowsVenueQuotes = showsVenueQuotes })) { Context = context };

    private OptionChainHub CockpitHub(HubCallerContext context) =>
        new(FeedsOver(new OneUpdateThenSilence(UpdateWithDeskFair)), venues, pricingInputs, deskMarks, new PricingSheetValuation(FeedsOver(new OneUpdateThenSilence(UpdateWithDeskFair)), Substitute.For<IGrainFactory>(), TestClock.Current), TestClock.Current, metrics, Options.Create(new ClientSiteOptions())) { Context = context };

    private static async Task<TraderBoardMessage> FirstBoardOf(IAsyncEnumerable<TraderBoardMessage> stream)
    {
        await using var boards = stream.GetAsyncEnumerator(TestContext.Current.CancellationToken);
        (await boards.MoveNextAsync()).ShouldBeTrue();
        return boards.Current;
    }

    [Fact]
    public async Task The_client_site_streams_a_chain_without_the_desk_fair_even_to_a_trader()
    {
        var board = await FirstBoardOf(ClientHub(SignedInWith(DeskRoles.Trader)).StreamTheoreticalValues("BTC", "2026-12-25", TestContext.Current.CancellationToken));

        board.MeasureNamed("TheoreticalValue").ShouldBe([3_000]);
        double.IsNaN(board.MeasureNamed("DeskFairValue")[0]).ShouldBeTrue();
    }

    [Fact]
    public async Task The_cockpit_streams_the_desk_fair_to_a_trader_and_hides_it_from_anyone_else()
    {
        var traderBoard = await FirstBoardOf(CockpitHub(SignedInWith(DeskRoles.Trader)).StreamTheoreticalValues("BTC", "2026-12-25", TestContext.Current.CancellationToken));
        var clientBoard = await FirstBoardOf(CockpitHub(SignedInWith("client")).StreamTheoreticalValues("BTC", "2026-12-25", TestContext.Current.CancellationToken));

        traderBoard.MeasureNamed("DeskFairValue").ShouldBe([3_120]);
        double.IsNaN(clientBoard.MeasureNamed("DeskFairValue")[0]).ShouldBeTrue();
    }

    [Fact]
    public async Task A_badly_formatted_expiry_is_refused_before_any_stream_opens()
    {
        var stream = ClientHub(SignedInWith("client")).StreamTheoreticalValues("BTC", "25/12/2026", TestContext.Current.CancellationToken);

        (await Should.ThrowAsync<HubException>(() => FirstBoardOf(stream))).Message.ShouldContain("yyyy-MM-dd");
    }

    [Fact]
    public async Task Venues_are_described_on_both_sites()
    {
        venues.DescribeAsync("BTC").Returns([new VenueHealthLine("deribit", 60_000, DateTimeOffset.UnixEpoch, true, DateTimeOffset.UnixEpoch, 12, true)]);

        (await ClientHub(SignedInWith("client")).DescribeVenues("BTC")).Select(venue => venue.Venue).ShouldBe(["deribit"]);
    }

    [Fact]
    public async Task A_trader_reads_how_a_quantity_of_an_option_would_be_split_over_its_venues()
    {
        var (optionId, expiry) = (Guid.NewGuid(), new DateOnly(2026, 12, 25));
        var route = new OptionRouteReading(1.5m, 0.5m, 1_004, 27, 1_533, [new OptionRouteShareReading("okx", 1.5m, 1_004, 27, ["BTC"])]);
        venues.DescribeOptionRouteAsync("BTC", expiry, optionId, true, 2m).Returns(new OptionRoutingReading(route, route with { Quantity = 2m, QuantityWithoutVenue = 0m, AveragePrice = null, Shares = [] }, 12.5));
        var hub = CockpitHub(SignedInWith(DeskRoles.Trader));

        var routing = (await hub.DescribeOptionRoute("BTC", "2026-12-25", optionId.ToString(), true, "2")).ShouldNotBeNull();

        (routing.Route.Quantity, routing.Route.QuantityWithoutVenue, routing.Route.AveragePrice, routing.Route.FeesInDollars, routing.SavedInDollars).ShouldBe(("1.5", "0.5", 1_004, 27, 12.5));
        var share = routing.Route.Shares.ShouldHaveSingleItem();
        (share.Venue, share.Quantity, share.Price, share.FeesInDollars, share.PremiumCurrencies.Single()).ShouldBe(("okx", "1.5", 1_004, 27, "BTC"));
        routing.BestSingleVenue.ShouldNotBeNull().Quantity.ShouldBe("2");
        (await hub.DescribeOptionRoute("BTC", "2026-12-25", Guid.NewGuid().ToString(), true, "2")).ShouldBeNull();
        await Should.ThrowAsync<HubException>(() => hub.DescribeOptionRoute("BTC", "2026-12-25", "an option", true, "2"));
        await Should.ThrowAsync<HubException>(() => hub.DescribeOptionRoute("BTC", "2026-12-25", optionId.ToString(), true, "0"));
        await Should.ThrowAsync<HubException>(() => hub.DescribeOptionRoute("BTC", "2026-12-25", optionId.ToString(), true, "many"));
    }

    [Fact]
    public async Task The_cockpit_reads_the_pegs_of_the_stablecoins()
    {
        venues.DescribeStablecoinPegsAsync().Returns(
        [
            new StablecoinPegReading("USDC", "USD", 0.996, -0.004, DateTimeOffset.UnixEpoch.AddSeconds(2), "Strained"),
            new StablecoinPegReading("EURC", "EUR", null, null, null, "Unknown"),
        ]);

        (await CockpitHub(SignedInWith(DeskRoles.Trader)).DescribeStablecoinPegs()).ShouldBe(
        [
            new StablecoinPegMessage("USDC", "USD", 0.996, -0.004, 2_000, "Strained"),
            new StablecoinPegMessage("EURC", "EUR", null, null, null, "Unknown"),
        ]);
    }

    [Fact]
    public async Task The_cockpit_reads_the_term_structure_of_the_at_the_money_volatility_with_the_25_delta_risk_reversal_and_butterfly()
    {
        var comparedAt = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        venues.DescribeVolatilitySurfaceAsync("BTC").Returns(new VolatilitySurfaceReading(comparedAt, 3, 0, 0, [],
        [
            new SurfaceSliceReading(0.5, 0.48, -0.3, 0.2, -0.04, 0.01),
            new SurfaceSliceReading(0.1, 0.55, -0.3, 0.2),
            new SurfaceSliceReading(0.3, double.NaN, -0.3, 0.2, -0.02, 0.005),
        ]));
        venues.DescribeVolatilitySurfaceAsync("ETH").Returns((VolatilitySurfaceReading?)null);
        var hub = CockpitHub(SignedInWith(DeskRoles.Trader));

        var structure = (await hub.DescribeVolatilityTermStructure("BTC")).ShouldNotBeNull();

        structure.ComparedAtUnixMilliseconds.ShouldBe(comparedAt.ToUnixTimeMilliseconds());
        structure.Points.ShouldBe([new VolatilityTermPointMessage(0.1, 0.55, null, null), new VolatilityTermPointMessage(0.5, 0.48, -0.04, 0.01)]);
        (await hub.DescribeVolatilityTermStructure("ETH")).ShouldBeNull();
    }

    [Fact]
    public async Task A_client_reads_the_at_the_money_volatility_by_expiry_without_the_desk_wings()
    {
        venues.DescribeVolatilitySurfaceAsync("BTC").Returns(new VolatilitySurfaceReading(DateTimeOffset.UnixEpoch, 3, 0, 0, [],
        [
            new SurfaceSliceReading(0.5, 0.48, -0.3, 0.2, -0.04, 0.01),
            new SurfaceSliceReading(0.1, 0.55, -0.3, 0.2),
            new SurfaceSliceReading(0.3, double.NaN, -0.3, 0.2),
            new SurfaceSliceReading(double.NaN, 0.6, -0.3, 0.2),
        ]));
        venues.DescribeVolatilitySurfaceAsync("ETH").Returns((VolatilitySurfaceReading?)null);
        var hub = ClientHub(SignedInWith("client"));

        (await hub.DescribeAtTheMoneyTermStructure("BTC")).ShouldBe([new AtTheMoneyTermPointMessage(0.1, 0.55), new AtTheMoneyTermPointMessage(0.5, 0.48)]);
        (await hub.DescribeAtTheMoneyTermStructure("ETH")).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_spot_of_the_last_day_is_described_on_both_sites_in_unix_milliseconds()
    {
        var sampledAt = new DateTimeOffset(2026, 12, 20, 9, 15, 0, TimeSpan.Zero);
        venues.DescribeSpotHistoryAsync("BTC").Returns(new SpotHistoryReading([sampledAt], [60_000], 58_000, 60_250));

        foreach (var hub in new[] { ClientHub(SignedInWith("client")), CockpitHub(SignedInWith(DeskRoles.Trader)) })
        {
            var history = await hub.DescribeSpotHistory("BTC");

            history.SampledAtUnixMilliseconds.ShouldBe([sampledAt.ToUnixTimeMilliseconds()]);
            history.Prices.ShouldBe([60_000]);
            history.PriceADayBefore.ShouldBe(58_000);
            history.Spot.ShouldBe(60_250);
        }
    }

    [Fact]
    public async Task The_cockpit_reads_every_mark_held_on_an_underlying_with_the_instant_it_goes_back_to_the_market()
    {
        deskMarks.DescribeHeldAsync("BTC").Returns([new HeldDeskMarks(new DateOnly(2027, 1, 29), 1.5, -0.25, 4, "alice", DateTimeOffset.UnixEpoch.AddHours(1))]);

        (await CockpitHub(SignedInWith(DeskRoles.Trader)).DescribeHeldDeskMarks("BTC"))
            .ShouldHaveSingleItem()
            .ShouldBe(new HeldDeskMarksMessage("BTC", "2027-01-29", 1.5, -0.25, "alice", 3_600_000));
    }

    [Fact]
    public async Task The_cockpit_reads_and_changes_the_marks_in_the_name_of_the_trader_and_reads_the_pricing_inputs()
    {
        var expiry = new DateOnly(2026, 12, 25);
        var view = new DeskVolatilityMarksView(expiry, 2, -1, 3, []);
        deskMarks.DescribeAsync("BTC", expiry).Returns(view);
        deskMarks.ChangeAsync("BTC", expiry, 1, 0, 3, "alice", "smile").Returns(new DeskVolatilityMarksChange(true, null, view with { Version = 4 }));
        pricingInputs.DescribeAsync("BTC", expiry).Returns((PricingInputsReading?)null);
        var hub = CockpitHub(SignedInWith(DeskRoles.Trader));

        (await hub.DescribeDeskVolatilityMarks("BTC", "2026-12-25")).Version.ShouldBe(3);
        (await hub.ChangeDeskVolatilityMarks("BTC", "2026-12-25", 1, 0, 3, "smile")).IsAccepted.ShouldBeTrue();
        (await hub.DescribePricingInputs("BTC", "2026-12-25")).ShouldBeNull();
        await Should.ThrowAsync<HubException>(() => hub.DescribeDeskVolatilityMarks("BTC", "2026/12/25"));
    }

    [Fact]
    public async Task Without_a_redistribution_licence_a_client_sees_neither_venue_quotes_nor_venue_spots_and_a_trader_still_does()
    {
        venues.DescribeAsync("BTC").Returns([new VenueHealthLine("deribit", 60_000, DateTimeOffset.UnixEpoch, true, DateTimeOffset.UnixEpoch, 3, true)]);

        var client = await FirstBoardOf(ClientHub(SignedInWith("client"), showsVenueQuotes: false).StreamTheoreticalValues("BTC", "2026-12-25", TestContext.Current.CancellationToken));
        var trader = await FirstBoardOf(CockpitHub(SignedInWith(DeskRoles.Trader)).StreamTheoreticalValues("BTC", "2026-12-25", TestContext.Current.CancellationToken));

        foreach (var measure in TraderBoardMeasures.VenueQuotes)
        {
            client.Measures[measure].ShouldAllBe(value => double.IsNaN(value));
        }

        client.MeasureNamed("TheoreticalValue").ShouldBe([3_000]);
        client.MeasureNamed("ModelVolatility").ShouldBe([0.5]);
        client.SpotPrice.ShouldBe(60_000);
        trader.MeasureNamed("TickSize").ShouldBe([5]);
        (await ClientHub(SignedInWith("client"), showsVenueQuotes: false).DescribeVenues("BTC")).ShouldBeEmpty();
        (await CockpitHub(SignedInWith(DeskRoles.Trader)).DescribeVenues("BTC")).ShouldHaveSingleItem();
    }

    private sealed class OneUpdateThenSilence(OptionChainTheoreticalValuesUpdate update) : IOptionChainUpstream
    {
        public async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(string optionChainKey, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return update;
            await Task.Delay(Timeout.InfiniteTimeSpan, TestClock.Current, cancellationToken);
        }
    }

    [Fact]
    public async Task The_cockpit_reads_what_a_chain_was_valued_with_for_the_expiry_asked()
    {
        var expiry = new DateOnly(2026, 12, 25);
        pricingInputs.DescribeAsync("BTC", expiry).Returns(new PricingInputsReading(7, 0.5, 0.04, 0, false, false, 60_000, 0.1, 60_200, "Smile", 12, 0.52, "PutCallParity", 3, 0.041, 0, 0.996));

        var inputs = (await CockpitHub(SignedInWith(DeskRoles.Trader)).DescribePricingInputs("BTC", "2026-12-25")).ShouldNotBeNull();

        (inputs.ParametersVersion, inputs.Forward, inputs.VolatilitySource, inputs.SmileStrikes).ShouldBe((7, 60_200, "Smile", 12));
        await Should.ThrowAsync<HubException>(() => CockpitHub(SignedInWith(DeskRoles.Trader)).DescribePricingInputs("BTC", "25/12/2026"));
        await pricingInputs.DidNotReceive().DescribeAsync(Arg.Any<string>(), Arg.Is<DateOnly>(date => date != expiry));
    }

    [Theory]
    [InlineData("alice", "user-1", "alice")]
    [InlineData(null, "user-1", "user-1")]
    [InlineData("", "user-1", "user-1")]
    [InlineData(null, null, "desk")]
    public async Task A_marks_change_is_made_in_the_name_of_the_trader_else_of_its_identifier_else_of_the_desk(string? username, string? identifier, string changedBy)
    {
        var expiry = new DateOnly(2026, 12, 25);
        var view = new DeskVolatilityMarksView(expiry, 0, 0, 1, []);
        deskMarks.ChangeAsync(Arg.Any<string>(), Arg.Any<DateOnly>(), Arg.Any<double>(), Arg.Any<double>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string?>()).Returns(new DeskVolatilityMarksChange(true, null, view));
        var context = Substitute.For<HubCallerContext>();
        Claim[] claims = username is null ? [] : [new Claim("preferred_username", username)];
        context.User.Returns(new ClaimsPrincipal(new ClaimsIdentity(claims, "cookie")));
        context.UserIdentifier.Returns(identifier);

        await CockpitHub(context).ChangeDeskVolatilityMarks("BTC", "2026-12-25", 1, 0, 1, null);

        await deskMarks.Received(1).ChangeAsync("BTC", expiry, 1, 0, 1, changedBy, null);
    }
}
