using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Pricing.Contracts;
using Quoting.Contracts;
using TraderAgent.Adapters.Readings;
using TraderAgent.Entities;

namespace TraderAgent.Adapters.Tests;

public sealed class WatchedDeskTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid Request = new("11111111-1111-1111-1111-111111111111");

    private readonly IGrainFactory grains = Substitute.For<IGrainFactory>();
    private readonly IQuoteBlotterGrain blotter = Substitute.For<IQuoteBlotterGrain>();
    private readonly IUnderlyingGrain bitcoin = Substitute.For<IUnderlyingGrain>();
    private readonly IDeskVolatilityMarksGrain bitcoinMarks = Substitute.For<IDeskVolatilityMarksGrain>();
    private readonly WatchedDesk desk;

    public WatchedDeskTests()
    {
        grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).Returns(blotter);
        grains.GetGrain<IUnderlyingGrain>("BTC").Returns(bitcoin);
        grains.GetGrain<IDeskVolatilityMarksGrain>("BTC").Returns(bitcoinMarks);
        bitcoin.DescribeVenuesAsync().Returns([]);
        bitcoinMarks.DescribeHeldAsync().Returns([]);
        Holds([], vega: 0);
        Shows();
        desk = new WatchedDesk(new DeskReadings(grains, new FakeTimeProvider(Now)), new TraderAgentOptions { WatchedUnderlyings = ["BTC"] }, new FakeTimeProvider(Now));
    }

    private void Holds(DeskUnderlyingExposure[] exposure, decimal vega, decimal mostDelta = 1_000_000, decimal mostVega = 5_000) =>
        blotter.DescribeDeskAsync().Returns(new DeskQuotingStatus(false, null, null, null, exposure, vega, mostDelta, mostVega));

    private void Shows(params QuoteStreamView[] requests) => blotter.WatchAsync(Arg.Any<CancellationToken>()).Returns(_ => Once(requests));

    private static async IAsyncEnumerable<IReadOnlyList<QuoteStreamView>> Once(IReadOnlyList<QuoteStreamView> requests)
    {
        await Task.CompletedTask;
        yield return requests;
    }

    private static QuoteStreamView RequestIn(string status, string strategy = "") =>
        new(
            Request, "client-7", Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 50_000.00m, "Call", 2.50m, status, "Automatic", 1, 3, 1_200, 1_210, 9,
            Now.AddSeconds(2), 1_205.5, 5, Now.AddMinutes(5), null, null, 0, 1, 1_195, 1_215, null, [], strategy, [], 0.5, []);

    private async Task<IReadOnlyList<DeskEvent>> EventsAsync(params FollowedChain[] followed) => (await desk.LookAsync(new TraderFocus([.. followed], 5), TestContext.Current.CancellationToken)).ShouldNotBeNull().Holding;

    [Fact]
    public async Task A_calm_desk_holds_no_event() => (await EventsAsync()).ShouldBeEmpty();

    [Fact]
    public async Task An_exposure_is_told_from_four_fifths_of_its_limit_whatever_its_sign()
    {
        Holds([new("BTC", -800_000, 0), new("ETH", 799_999, 0)], vega: -4_000);

        (await EventsAsync()).ShouldBe([
            new(DeskEventKind.ExposureNearItsLimit, "dollar-delta:BTC", "The net dollar delta of the desk on BTC is -800,000, for a limit of 1,000,000."),
            new(DeskEventKind.ExposureNearItsLimit, "vega", "The net vega of the desk is -4,000 per volatility point, for a limit of 5,000."),
        ]);
    }

    [Fact]
    public async Task A_desk_without_limit_is_never_near_it()
    {
        Holds([new("BTC", 800_000, 0)], vega: 10, mostDelta: 0, mostVega: 0);

        (await EventsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_venue_is_silent_once_it_had_a_spot_and_no_longer_refreshes_it()
    {
        bitcoin.DescribeVenuesAsync().Returns([
            new VenueHealthLine("Deribit", 46_800, Now.AddMinutes(-2), false, Now, 5, true),
            new VenueHealthLine("OKX", 46_800, Now, true, null, 0, false),
            new VenueHealthLine("Alpaca", double.NaN, null, false, Now, 5, true),
        ]);

        (await EventsAsync()).ShouldBe([new(DeskEventKind.VenueWentSilent, "BTC:Deribit", "Deribit no longer sends a fresh BTC spot, its last one is of 2026-12-28T14:58:00Z.")]);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("Call spread", " (Call spread)")]
    public async Task A_request_is_told_while_it_streams(string strategy, string told)
    {
        Shows(RequestIn("Streaming", strategy));

        (await EventsAsync()).ShouldBe([new(DeskEventKind.RequestOpened, Request.ToString(), $"A client opened the request {Request}: 2.5 × BTC 2027-01-29 50000 Call{told}.")]);
    }

    [Fact]
    public async Task A_request_that_no_longer_streams_is_not_an_event()
    {
        Shows(RequestIn("Pulled"));

        (await EventsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Desk_marks_are_told_half_an_hour_before_they_go_back_to_the_market()
    {
        bitcoinMarks.DescribeHeldAsync().Returns([
            new HeldDeskMarks(new DateOnly(2027, 1, 29), 1.5, -0.25, 4, "ada", Now.AddMinutes(30)),
            new HeldDeskMarks(new DateOnly(2027, 3, 26), 2, 0, 1, "ada", Now.AddMinutes(30).AddTicks(1)),
        ]);

        (await EventsAsync()).ShouldBe([
            new(DeskEventKind.DeskMarksAboutToEnd, "BTC:2027-01-29:4", "The desk marks of BTC 2027-01-29 (1.5 points at the money, -0.25 in skew) go back to the market at 2026-12-28T15:30:00Z unless a trader sets them again."),
        ]);
    }

    [Fact]
    public async Task A_desk_that_does_not_answer_gives_no_sight()
    {
        blotter.WatchAsync(Arg.Any<CancellationToken>()).Returns(_ => throw new ReadingUnavailableException("The blotter did not answer in time."));

        (await desk.LookAsync(new TraderFocus([], 5), TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    private static readonly FollowedChain January = new("BTC", new DateOnly(2027, 1, 29));

    private void Offers(FollowedChain chain, EdgeReading[] edges, CrossedMarketReading[] crossedMarkets)
    {
        var grain = Substitute.For<IOptionChainGrain>();
        grain.DescribeOpportunitiesAsync(5).Returns(new ChainOpportunitiesReading(edges, crossedMarkets));
        grains.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(chain.UnderlyingSymbol, chain.ExpiryDate)).Returns(grain);
    }

    [Theory]
    [InlineData(true, "buy")]
    [InlineData(false, "sell")]
    public async Task Only_the_best_opportunity_of_each_kind_is_told_for_a_followed_chain(bool isToBuy, string action)
    {
        Offers(
            January,
            [
                new EdgeReading(Guid.NewGuid(), 65_000, OptionRightCode.Call, isToBuy, 520, 3, 551.25, 31.25, 6.25),
                new EdgeReading(Guid.NewGuid(), 66_000, OptionRightCode.Call, true, 420, 3, 447, 27, 5.4),
            ],
            [
                new CrossedMarketReading(Guid.NewGuid(), 55_000, OptionRightCode.Put, "okx", 800, "bybit", 900, 2, 36, 64),
                new CrossedMarketReading(Guid.NewGuid(), 54_000, OptionRightCode.Put, "okx", 700, "bybit", 750, 2, 36, 14),
            ]);

        var sight = (await desk.LookAsync(new TraderFocus([January], 5), TestContext.Current.CancellationToken)).ShouldNotBeNull();

        sight.Chains.ShouldBe(["BTC:2027-01-29"]);
        sight.Holding.ShouldBe([
            new(DeskEventKind.VenuesCrossed, "BTC:2027-01-29", "Two venues cross on BTC 2027-01-29 55000 Put: bought at 800 on okx and sold at 900 on bybit, it leaves 64 dollars per unit after fees."),
            new(DeskEventKind.EdgeBeyondTheThreshold, "BTC:2027-01-29", $"The best edge on BTC 2027-01-29 is to {action} the 65000 Call at 520, 6.3 ticks from the desk fair price of 551.25; the trader asked to hear from 5 ticks."),
        ]);
    }

    [Fact]
    public async Task A_followed_chain_without_opportunity_tells_nothing()
    {
        Offers(January, [], []);

        (await EventsAsync(January)).ShouldBeEmpty();
    }
}
