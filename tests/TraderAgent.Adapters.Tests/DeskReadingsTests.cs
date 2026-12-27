using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Pricing.Contracts;
using Quoting.Contracts;
using TraderAgent.Adapters.Readings;

namespace TraderAgent.Adapters.Tests;

public sealed class DeskReadingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Expiry = new(2027, 1, 29);

    private readonly IGrainFactory grains = Substitute.For<IGrainFactory>();
    private readonly IQuoteBlotterGrain blotter = Substitute.For<IQuoteBlotterGrain>();
    private readonly FakeTimeProvider time = new(Now);
    private readonly DeskReadings readings;

    public DeskReadingsTests()
    {
        grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).Returns(blotter);
        readings = new DeskReadings(grains, time);
    }

    private static QuoteStreamView Request(string status = "Streaming", int expiresInMinutes = 5) =>
        new(
            Guid.NewGuid(), "client-7", Guid.NewGuid(), "BTC", Expiry, 50_000, "Call", 2, status, "Automatic", 1, 3, 1_200, 1_210, 9,
            Now.AddSeconds(2), 1_205.5, 5, Now.AddMinutes(expiresInMinutes), null, null, 0, 1, 1_195, 1_215, null,
            [new QuoteStreamDecision(Now, "client-7", "Opened", "2 BTC"), new QuoteStreamDecision(Now, "Acme", "Watched", ""), new QuoteStreamDecision(Now, "ada", "Skewed", "3 ticks")],
            "", [], 0.5,
            [new LegPricingView(Guid.NewGuid(), 1_205.5, 0.55, 70, 47_100, 46_800, 12, "Smile", "Parity", double.NaN, 4, 1_195, 1_215)],
            ClientName: "Acme");

    [Fact]
    public async Task The_spot_is_read_with_its_last_day()
    {
        var bitcoin = Substitute.For<IUnderlyingGrain>();
        grains.GetGrain<IUnderlyingGrain>("BTC").Returns(bitcoin);
        bitcoin.DescribeCompositeSpotAsync().Returns(new CompositeSpotReading(46_800, Now));
        bitcoin.DescribeSpotHistoryAsync().Returns(new SpotHistoryReading([Now.AddMinutes(-30), Now.AddMinutes(-15)], [47_000, 46_900], 46_000));

        var reading = await readings.DescribeSpotAsync(" btc ");

        (reading.UnderlyingSymbol, reading.CompositeSpot, reading.QuotedAt, reading.PriceADayBefore).ShouldBe(("BTC", 46_800, Now, 46_000));
        reading.LastDay.ShouldBe([new SpotSample(Now.AddMinutes(-30), 47_000), new SpotSample(Now.AddMinutes(-15), 46_900)]);
    }

    [Fact]
    public async Task A_venue_without_a_spot_says_nothing_instead_of_a_number_json_cannot_write()
    {
        var bitcoin = Substitute.For<IUnderlyingGrain>();
        grains.GetGrain<IUnderlyingGrain>("BTC").Returns(bitcoin);
        bitcoin.DescribeVenuesAsync().Returns([new VenueHealthLine("OKX", double.NaN, null, false, Now, 9, true), new VenueHealthLine("Deribit", 46_790, Now, true, Now, 11, true)]);

        (await readings.DescribeVenuesAsync("BTC")).ShouldBe([new VenueReading("OKX", null, null, false, Now, 9, true), new VenueReading("Deribit", 46_790, Now, true, Now, 11, true)]);
    }

    [Fact]
    public async Task The_desk_marks_of_an_expiry_are_read_with_their_latest_changes()
    {
        var marks = Substitute.For<IDeskVolatilityMarksGrain>();
        grains.GetGrain<IDeskVolatilityMarksGrain>("BTC").Returns(marks);
        marks.DescribeAsync(Expiry).Returns(new DeskVolatilityMarksView(Expiry, 1.5, -0.5, 7, [new DeskVolatilityMarksRevision(7, 1.5, -0.5, "ada", Now, "the smile lags")]));

        var reading = await readings.DescribeDeskMarksAsync(" btc ", "2027-01-29");

        (reading.UnderlyingSymbol, reading.ExpiryDate, reading.AtTheMoneyShift, reading.SkewShift).ShouldBe(("BTC", Expiry, 1.5, -0.5));
        reading.LatestChanges.ShouldBe([new DeskMarksChangeLine(Now, "ada", 1.5, -0.5, "the smile lags")]);
    }

    [Fact]
    public async Task The_inputs_of_a_chain_are_read_from_that_chain()
    {
        var chain = Substitute.For<IOptionChainGrain>();
        grains.GetGrain<IOptionChainGrain>("BTC|2027-01-29").Returns(chain);
        chain.DescribePricingInputsAsync().Returns(new PricingInputsReading(12, 0.6, 0.04, 0.01, true, false, 46_800, 0.1, 47_100, "Smile", 14, 0.55, "Parity", 5, 0.05, double.NaN, 0.995));

        var inputs = await readings.DescribeChainInputsAsync("btc", "2027-01-29");

        inputs.ShouldBe(new ChainInputsReading("BTC", Expiry, 46_800, 47_100, 0.1, "Smile", 0.55, 14, "Parity", 0.05, null, 0.995, 12, 0.6, true, false));
    }

    [Theory]
    [InlineData("2027-01-29", "not valued yet")]
    [InlineData("29/01/2027", "yyyy-MM-dd")]
    public async Task A_chain_that_cannot_be_read_says_why(string expiryDate, string reason)
    {
        var chain = Substitute.For<IOptionChainGrain>();
        grains.GetGrain<IOptionChainGrain>(Arg.Any<string>()).Returns(chain);
        chain.DescribePricingInputsAsync().Returns((PricingInputsReading?)null);

        (await Should.ThrowAsync<ReadingUnavailableException>(() => readings.DescribeChainInputsAsync("BTC", expiryDate))).Message.ShouldContain(reason);
    }

    [Fact]
    public async Task Open_requests_come_first_and_the_blotter_never_names_the_client()
    {
        QuoteStreamView[] requests = [Request("Accepted", 9), Request("Streaming", 1), Request("Pulled", 2)];
        blotter.WatchAsync(Arg.Any<CancellationToken>()).Returns(Once(requests));

        var lines = await readings.DescribeRequestsAsync(TestContext.Current.CancellationToken);

        lines.Select(line => line.Status).ShouldBe(["Pulled", "Streaming", "Accepted"]);
        lines[0].ShouldBe(new RequestLine(requests[2].RequestId, "BTC", Expiry, 50_000, "Call", "", 2, "Pulled", 1_200, 1_210, Now.AddMinutes(2)));
        lines.ShouldAllBe(line => !line.ToString().Contains("client-7") && !line.ToString().Contains("Acme"));
    }

    [Fact]
    public async Task At_most_a_hundred_requests_are_read()
    {
        blotter.WatchAsync(Arg.Any<CancellationToken>()).Returns(Once([.. Enumerable.Range(0, 101).Select(_ => Request())]));

        (await readings.DescribeRequestsAsync(TestContext.Current.CancellationToken)).Count.ShouldBe(100);
    }

    [Fact]
    public async Task A_silent_blotter_is_told_after_ten_seconds()
    {
        blotter.WatchAsync(Arg.Any<CancellationToken>()).Returns(call => Never(call.Arg<CancellationToken>()));

        var reading = readings.DescribeRequestsAsync(TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(10));

        (await Should.ThrowAsync<ReadingUnavailableException>(() => reading)).Message.ShouldContain("in time");
    }

    [Fact]
    public async Task The_pricing_of_a_request_is_read_with_its_trace_and_its_decisions_without_naming_the_client()
    {
        var view = Request();
        var request = Substitute.For<IQuoteStreamGrain>();
        grains.GetGrain<IQuoteStreamGrain>(view.RequestId).Returns(request);
        request.DescribeAsync().Returns(view);

        var pricing = await readings.DescribeRequestPricingAsync(view.RequestId.ToString());

        (pricing.PricingMode, pricing.QuoteVersion, pricing.TheoreticalValue, pricing.HalfSpreadInTicks, pricing.SkewInTicks, pricing.SizeTicksOnBid, pricing.SizeTicksOnAsk, pricing.VolatilityShiftInPoints)
            .ShouldBe(("Automatic", 9, 1_205.5, 1, 3, 0, 1, 0.5));
        pricing.PricedWith.ShouldBe([new LegTrace(1_205.5, null, 0.55, 70, 47_100, 46_800, 12, 4, "Smile", "Parity", 1_195, 1_215)]);
        pricing.LatestDecisions.Select(decision => decision.DecidedBy).ShouldBe(["client", "client", "ada"]);
    }

    [Fact]
    public async Task A_request_the_desk_does_not_hold_says_so()
    {
        var unknown = Guid.NewGuid();
        var request = Substitute.For<IQuoteStreamGrain>();
        grains.GetGrain<IQuoteStreamGrain>(unknown).Returns(request);
        request.DescribeAsync().ThrowsAsync(new QuoteStreamUnavailableException("never opened"));

        (await Should.ThrowAsync<ReadingUnavailableException>(() => readings.DescribeRequestPricingAsync(unknown.ToString()))).Message.ShouldContain(unknown.ToString());
        (await Should.ThrowAsync<ReadingUnavailableException>(() => readings.DescribeRequestPricingAsync("the first one"))).Message.ShouldContain("describe_requests");
    }

    [Fact]
    public async Task The_desk_is_read_with_its_halt_and_its_exposure_against_its_limits()
    {
        DeskUnderlyingExposure[] exposure = [new("BTC", 120_000, 300)];
        blotter.DescribeDeskAsync().Returns(new DeskQuotingStatus(true, Now, "ada", "venue outage", exposure, 300, 1_000_000, 5_000));

        var desk = await readings.DescribeDeskAsync();

        desk.ShouldBe(new DeskReading(true, Now, "ada", "venue outage", exposure, 1_000_000, 300, 5_000));
    }

    private static async IAsyncEnumerable<IReadOnlyList<QuoteStreamView>> Once(QuoteStreamView[] requests)
    {
        await Task.CompletedTask;
        yield return requests;
    }

    private static async IAsyncEnumerable<IReadOnlyList<QuoteStreamView>> Never([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var silence = new TaskCompletionSource();
        await using var stop = cancellationToken.Register(() => silence.TrySetCanceled(cancellationToken));
        await silence.Task;
        yield break;
    }
}
