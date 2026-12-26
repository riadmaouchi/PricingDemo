using NSubstitute;
using Quoting.Adapters;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class CompareQuotingRulesTests
{
    private static readonly DateTimeOffset Open = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption Call = new(new Guid(1, 0, 0, new byte[8]), "BTC", new DateOnly(2026, 12, 25), 60_000, QuotedRight.Call);
    private static readonly QuotedOption LaterCall = new(new Guid(2, 0, 0, new byte[8]), "BTC", new DateOnly(2027, 1, 29), 60_000, QuotedRight.Call);
    private static readonly LiveQuoting Live = new LiveQuotingOptions().ToLiveQuoting();
    private static readonly TimeSpan ReplayOfOneRequest = TimeSpan.FromSeconds(182);

    private static RecordedRequest Request(int number, decimal? tradedAt, double seconds = 0, QuotedStrategy? strategy = null, ClientSide side = ClientSide.Buy) =>
        new(new Guid(number, 9, 9, new byte[8]), "client", strategy ?? QuotedStrategy.OfOneOption(Call), 1m, Open.AddSeconds(seconds), tradedAt is { } price ? new RecordedTrade(side, price) : null);

    private static QuotingRulesToCompare Comparison(params int[] halfSpreads) =>
        new("BTC", Open, Open.AddHours(1), TimeSpan.Zero, ClientTiers.None, [.. halfSpreads.Select(halfSpread => new AutoPricingRules([new AutoPricingRule(null, 0m, halfSpread, 0)]))]);

    private static IRecordedRequests Recorded(params RecordedRequest[]? requests)
    {
        var recorded = Substitute.For<IRecordedRequests>();
        recorded.SettledBetweenAsync("BTC", Open, Open.AddHours(1), Arg.Any<CancellationToken>()).Returns(requests);
        return recorded;
    }

    private sealed class FlatMarket(double fair = 1_000) : IRecordedValuations
    {
        public List<(DateOnly ExpiryDate, ReplayedPeriod Period, int Options)> Read { get; } = [];

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>>?> OfOptionsAsync(string underlyingSymbol, DateOnly expiryDate, IReadOnlySet<Guid> optionIds, ReplayedPeriod period, CancellationToken cancellationToken)
        {
            Read.Add((expiryDate, period, optionIds.Count));
            IReadOnlyList<PricedInstant> priced = [.. Enumerable.Range(0, (int)period.Duration.TotalSeconds).Select(second => PricedAt(period.From.AddSeconds(second)))];
            return Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>>?>(optionIds.ToDictionary(optionId => optionId, _ => priced));
        }

        private PricedInstant PricedAt(DateTimeOffset at) =>
            new(at, new OptionPricingInputs(fair, 5m, ScreenMarket.None, new PricingConditions(0.5, 40, 60_000, 60_000, 1, "Smile", null, ValuedAt: at, Delta: 0.5)));
    }

    private static Task<QuotingRulesComparison?> CompareAsync(IRecordedRequests requests, IRecordedValuations valuations, QuotingRulesToCompare comparison) =>
        new CompareQuotingRules(requests, valuations, Live).RunAsync(comparison, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Each_setting_meets_the_same_requests_and_a_wider_one_loses_those_it_no_longer_serves()
    {
        var market = new FlatMarket();

        var compared = (await CompareAsync(Recorded(Request(1, 1_005m), Request(2, 1_010m, 30), Request(3, null, 40)), market, Comparison(1, 2, 3))).ShouldNotBeNull();

        (compared.RecordedRequests, compared.WithoutATrade, compared.WithoutAMarket).ShouldBe((3, 1, 0));
        compared.Reports.Select(report => (report.Requests, report.Trades.Count, report.EdgeInDollars)).ShouldBe([(2, 2, 10m), (2, 1, 10m), (2, 0, 0m)]);
        compared.Reports[0].MarkOutInDollarsByHorizon[60_000].ShouldBe(10m);
        market.Read.ShouldBe([(Call.ExpiryDate, new ReplayedPeriod(Open, Open.AddSeconds(30) + ReplayOfOneRequest), 1)]);
    }

    [Fact]
    public async Task Requests_far_apart_and_legs_of_other_expiries_are_replayed_on_their_own_periods()
    {
        var market = new FlatMarket();
        var calendar = QuotedStrategy.Of("Calendar", [new StrategyLeg(LaterCall, 1, ClientSide.Buy), new StrategyLeg(Call, 1, ClientSide.Sell)]);

        var compared = (await CompareAsync(Recorded(Request(1, 1_005m), Request(2, 100m, 1_000, calendar)), market, Comparison(1))).ShouldNotBeNull();

        market.Read.ShouldBe(
        [
            (Call.ExpiryDate, new ReplayedPeriod(Open, Open + ReplayOfOneRequest), 1),
            (Call.ExpiryDate, new ReplayedPeriod(Open.AddSeconds(1_000), Open.AddSeconds(1_000) + ReplayOfOneRequest), 1),
            (LaterCall.ExpiryDate, new ReplayedPeriod(Open.AddSeconds(1_000), Open.AddSeconds(1_000) + ReplayOfOneRequest), 1),
        ], ignoreOrder: true);
        compared.MarketToReplay.ShouldBe(3 * ReplayOfOneRequest);
        compared.Reports.ShouldHaveSingleItem().Trades.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_request_the_engine_could_not_value_is_counted_apart_and_never_as_a_lost_trade()
    {
        var compared = (await CompareAsync(Recorded(Request(1, 1_005m)), new FlatMarket(double.NaN), Comparison(1))).ShouldNotBeNull();

        (compared.RecordedRequests, compared.WithoutAMarket).ShouldBe((1, 1));
        compared.Reports.ShouldHaveSingleItem().Requests.ShouldBe(0);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, 0)]
    [InlineData(181, 0)]
    [InlineData(182, 1)]
    public async Task A_request_needs_a_value_within_its_own_period(int valuedAtSecond, int withoutAMarket)
    {
        var inputs = new OptionPricingInputs(1_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 40, 60_000, 60_000, 1, "Smile", null, ValuedAt: Open, Delta: 0.5));

        (await CompareAsync(Recorded(Request(1, 1_005m)), ValuedOnly(new Dictionary<Guid, IReadOnlyList<PricedInstant>> { [Call.OptionId] = [new PricedInstant(Open.AddSeconds(valuedAtSecond), inputs)] }), Comparison(1)))
            .ShouldNotBeNull().WithoutAMarket.ShouldBe(withoutAMarket);
    }

    [Fact]
    public async Task A_package_needs_a_value_for_each_of_its_legs()
    {
        var inputs = new OptionPricingInputs(1_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 40, 60_000, 60_000, 1, "Smile", null, ValuedAt: Open, Delta: 0.5));
        var calendar = QuotedStrategy.Of("Calendar", [new StrategyLeg(LaterCall, 1, ClientSide.Buy), new StrategyLeg(Call, 1, ClientSide.Sell)]);

        (await CompareAsync(Recorded(Request(1, 100m, 0, calendar)), ValuedOnly(new Dictionary<Guid, IReadOnlyList<PricedInstant>> { [Call.OptionId] = [new PricedInstant(Open, inputs)] }), Comparison(1)))
            .ShouldNotBeNull().WithoutAMarket.ShouldBe(1);
    }

    private static IRecordedValuations ValuedOnly(IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>> valued)
    {
        var valuations = Substitute.For<IRecordedValuations>();
        valuations.OfOptionsAsync(default!, default, default!, default, TestContext.Current.CancellationToken).ReturnsForAnyArgs(valued);
        return valuations;
    }

    [Fact]
    public async Task More_market_than_one_answer_can_replay_is_refused_before_it_is_read()
    {
        var market = new FlatMarket();
        var spreadOverTheHour = Enumerable.Range(0, 60).Select(number => Request(number, 1_005m, number * 200)).ToArray();

        var compared = (await CompareAsync(Recorded(spreadOverTheHour), market, Comparison(1))).ShouldNotBeNull();

        compared.IsTooLongToReplay.ShouldBeTrue();
        compared.Reports.ShouldBeEmpty();
        market.Read.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_history_that_does_not_answer_gives_no_comparison()
    {
        var marketOutOfReach = Substitute.For<IRecordedValuations>();
        marketOutOfReach.OfOptionsAsync(default!, default, default!, default, TestContext.Current.CancellationToken).ReturnsForAnyArgs((IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>>?)null);

        (await CompareAsync(Recorded(null), new FlatMarket(), Comparison(1))).ShouldBeNull();
        (await CompareAsync(Recorded(Request(1, 1_005m)), marketOutOfReach, Comparison(1))).ShouldBeNull();
    }

    [Fact]
    public void Periods_that_touch_are_read_once_and_a_long_one_in_parts()
    {
        ReplayedPeriod Minutes(double from, double before) => new(Open.AddMinutes(from), Open.AddMinutes(before));

        ReplayedPeriod.Joined([Minutes(8, 9), Minutes(0, 5), Minutes(1, 2), Minutes(5, 6)]).ShouldBe([Minutes(0, 6), Minutes(8, 9)]);
        Minutes(0, 25).SplitInto(TimeSpan.FromMinutes(10)).ShouldBe([Minutes(0, 10), Minutes(10, 20), Minutes(20, 25)]);
        Minutes(0, 10).SplitInto(TimeSpan.FromMinutes(10)).ShouldBe([Minutes(0, 10)]);
        Should.Throw<ArgumentOutOfRangeException>(() => Minutes(0, 1).SplitInto(TimeSpan.Zero).ToList());
    }
}
