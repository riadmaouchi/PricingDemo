using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Pricing.Contracts;
using Quoting.Adapters;
using Quoting.Entities;
using Quoting.UseCases;
using RequestHistory.Contracts.Grpc;

namespace Quoting.Backtester.Tests;

public sealed class RecordedRequestsTests
{
    private static readonly DateTimeOffset Open = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly Guid CallId = new(1, 0, 0, new byte[8]);

    private static SettledLeg Leg(int number, string right, string direction, int ratio = 1) =>
        new() { OptionId = new Guid(number, 0, 0, new byte[8]).ToString(), UnderlyingSymbol = "BTC", ExpiryDate = "2026-12-25", Strike = 60_000.5m.ToDecimalValue(), Right = right, Ratio = ratio, Direction = direction };

    private static SettledRequest Settled(params SettledLeg[] legs)
    {
        var settled = new SettledRequest { RequestId = Guid.NewGuid().ToString(), ClientId = "client", StrategyName = "Risk reversal", Quantity = 2.5m.ToDecimalValue(), RequestedAt = Timestamp.FromDateTimeOffset(Open), Outcome = "Expired" };
        settled.Legs.AddRange(legs);
        return settled;
    }

    [Fact]
    public void A_settled_request_is_read_back_with_its_legs_and_the_price_it_traded_at()
    {
        var single = Settled(Leg(1, "Put", "Buy"));
        single.Trade = new SettledTrade { TradeId = Guid.NewGuid().ToString(), ClientSide = "Sell", Price = 1_234.5m.ToDecimalValue() };

        var traded = RecordedRequestsOfTheHistory.RequestOf(single);
        var package = RecordedRequestsOfTheHistory.RequestOf(Settled(Leg(1, "Call", "Buy"), Leg(2, "Put", "Sell", 2)));

        (traded.ClientId, traded.Quantity, traded.RequestedAt, traded.Trade).ShouldBe(("client", 2.5m, Open, new RecordedTrade(ClientSide.Sell, 1_234.5m)));
        traded.Strategy.FirstOption.ShouldBe(new QuotedOption(CallId, "BTC", Christmas, 60_000.5m, QuotedRight.Put));
        package.Trade.ShouldBeNull();
        package.Strategy.Name.ShouldBe("Risk reversal");
        package.Strategy.Legs.Select(leg => (leg.Option.Right, leg.Direction, leg.Ratio)).ShouldBe([(QuotedRight.Call, ClientSide.Buy, 1), (QuotedRight.Put, ClientSide.Sell, 2)]);
    }

    private sealed class HistoryOutOfReach : RequestHistoryService.RequestHistoryServiceClient
    {
        public override AsyncServerStreamingCall<StreamSettledRequestsResponse> StreamSettledRequests(StreamSettledRequestsRequest request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default) =>
            throw new RpcException(new Status(StatusCode.Unavailable, "The request history is out of reach."));
    }

    [Fact]
    public async Task A_history_out_of_reach_or_not_configured_gives_no_request()
    {
        foreach (var history in new RequestHistoryService.RequestHistoryServiceClient?[] { null, new HistoryOutOfReach() })
        {
            (await new RecordedRequestsOfTheHistory(history, NullLogger<RecordedRequestsOfTheHistory>.Instance)
                .SettledBetweenAsync("BTC", Open, Open.AddHours(1), TestContext.Current.CancellationToken)).ShouldBeNull();
        }
    }

    private static OptionChainTheoreticalValuesUpdate Valued(DateTimeOffset at) =>
        new("BTC", Christmas, 1, at, 60_000, at, 1, false, false,
            OptionTheoreticalValueColumns.Of([new OptionTheoreticalValueLine(CallId, OptionRightCode.Call, 60_000, 1_000 + (at - Open).TotalMinutes, 0.5, 0.0001, 70, -90, 30, 990, 1_010, double.NaN, double.NaN, double.NaN, double.NaN, 5, 1, 1, 0.5)]),
            0.5, 60_000, "Smile", "PutCallParity");

    private static Task<IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>>?> ValuationsAsync(IRecordedChainReplay? replay, params Guid[] options) =>
        new RecordedValuationsOfTheReplay(replay, NullLogger<RecordedValuationsOfTheReplay>.Instance)
            .OfOptionsAsync("BTC", Christmas, options.ToHashSet(), new ReplayedPeriod(Open, Open.AddMinutes(15)), TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_long_period_is_valued_in_parts_and_only_the_options_asked_are_kept()
    {
        var replay = Substitute.For<IRecordedChainReplay>();
        replay.ReplayAsync("BTC", Christmas, Open, Open.AddMinutes(10), Arg.Any<CancellationToken>()).Returns([Valued(Open), Valued(Open.AddMinutes(9))]);
        replay.ReplayAsync("BTC", Christmas, Open.AddMinutes(10), Open.AddMinutes(15), Arg.Any<CancellationToken>()).Returns([Valued(Open.AddMinutes(12))]);
        var neverListed = Guid.NewGuid();

        var valued = (await ValuationsAsync(replay, CallId, neverListed)).ShouldNotBeNull();

        valued[CallId].Select(instant => (instant.At, instant.Inputs.TheoreticalValue)).ShouldBe([(Open, 1_000d), (Open.AddMinutes(9), 1_009d), (Open.AddMinutes(12), 1_012d)]);
        valued[CallId][0].Inputs.TickSize.ShouldBe(5m);
        valued[neverListed].ShouldBeEmpty();
    }

    [Fact]
    public async Task A_market_out_of_reach_gives_no_valuation_and_a_chain_never_listed_gives_none_of_its_options()
    {
        var outOfReach = Substitute.For<IRecordedChainReplay>();
        outOfReach.ReplayAsync(default!, default, default, default, TestContext.Current.CancellationToken).ThrowsAsyncForAnyArgs(new ReferenceDataUnavailableException("out of reach"));
        var neverListed = Substitute.For<IRecordedChainReplay>();
        neverListed.ReplayAsync(default!, default, default, default, TestContext.Current.CancellationToken).ReturnsForAnyArgs((IEnumerable<OptionChainTheoreticalValuesUpdate>?)null);

        (await ValuationsAsync(null, CallId)).ShouldBeNull();
        (await ValuationsAsync(outOfReach, CallId)).ShouldBeNull();
        (await ValuationsAsync(neverListed, CallId)).ShouldNotBeNull()[CallId].ShouldBeEmpty();
    }
}
