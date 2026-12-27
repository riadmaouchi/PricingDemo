using Grpc.Core;
using PricingParameters.Contracts.Grpc;
using PricingParameters.UseCases;
using EntityHold = PricingParameters.Entities.ExpiryPricingHold;
using EntityParameters = PricingParameters.Entities.UnderlyingPricingParameters;

namespace PricingParameters.Api.Tests;

public sealed class GrpcParametersServiceTests
{
    private sealed class CallForTests(CancellationToken cancellationToken) : ServerCallContext
    {
        protected override string MethodCore => "GetUnderlyingPricingParameters";

        protected override string HostCore => "test";

        protected override string PeerCore => "test";

        protected override DateTime DeadlineCore => DateTime.MaxValue;

        protected override Metadata RequestHeadersCore => [];

        protected override CancellationToken CancellationTokenCore => cancellationToken;

        protected override Metadata ResponseTrailersCore => [];

        protected override Status StatusCore { get; set; }

        protected override WriteOptions? WriteOptionsCore { get; set; }

        protected override AuthContext AuthContextCore => new(null, []);

        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotSupportedException();

        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }

    private static readonly UseCases.DailyMarket[] Recorded = [new(new DateOnly(2026, 12, 25), 47_777.5, 0.6393), new(new DateOnly(2026, 12, 26), 49_807.5, 0.6302)];

    private static GrpcUnderlyingPricingParametersService ServiceOver(ParametersForTests store) =>
        new(new BrowseUnderlyingPricingParameters(store), new ReadDailyMarkets(new BitcoinDays()));

    private sealed class BitcoinDays : IDailyMarketSource
    {
        public Task<IReadOnlyList<UseCases.DailyMarket>> ListFinishedDaysAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UseCases.DailyMarket>>(underlyingSymbol == "BTC" ? Recorded : []);
    }

    [Theory]
    [InlineData(" btc ", 2)]
    [InlineData("DOGE", 0)]
    public async Task The_daily_markets_of_an_underlying_are_listed_whatever_the_case_of_its_symbol(string underlying, int days)
    {
        var response = await ServiceOver(new ParametersForTests()).ListDailyMarkets(new ListDailyMarketsRequest { UnderlyingSymbol = underlying }, new CallForTests(TestContext.Current.CancellationToken));

        response.Days.Select(day => (day.Day, day.Price, day.ImpliedVolatility)).ShouldBe(((string, double, double)[])[.. new[] { ("2026-12-25", 47_777.5, 0.6393), ("2026-12-26", 49_807.5, 0.6302) }.Take(days)]);
    }

    [Fact]
    public async Task The_parameters_carry_the_holds_of_each_expiry_with_only_what_they_force()
    {
        var store = new ParametersForTests();
        var now = TestClock.Current.GetUtcNow();
        var parameters = EntityParameters.Define("BTC", 0.55, 0.04, 0, now).Parameters!;
        parameters.HoldExpiry(new EntityHold(new DateOnly(2027, 12, 31), 0.6, null, null), 1, now);
        parameters.HoldExpiry(new EntityHold(new DateOnly(2028, 1, 28), null, 0.05, 0.01), 2, now);
        store.Add(parameters);
        var service = ServiceOver(store);

        var response = await service.GetUnderlyingPricingParameters(new GetUnderlyingPricingParametersRequest { UnderlyingSymbol = "BTC" }, new CallForTests(TestContext.Current.CancellationToken));

        var holds = response.Parameters.ExpiryHolds;
        (holds.Count, response.Parameters.Version).ShouldBe((2, 3));
        (holds[0].ExpiryDate, holds[0].HasVolatility, holds[0].Volatility, holds[0].HasRiskFreeRate).ShouldBe(("2027-12-31", true, 0.6, false));
        (holds[1].HasVolatility, holds[1].RiskFreeRate, holds[1].DividendYield).ShouldBe((false, 0.05, 0.01));
    }

    [Fact]
    public async Task An_unknown_underlying_is_not_found()
    {
        var service = ServiceOver(new ParametersForTests());

        var refusal = await Should.ThrowAsync<RpcException>(() => service.GetUnderlyingPricingParameters(new GetUnderlyingPricingParametersRequest { UnderlyingSymbol = "DOGE" }, new CallForTests(TestContext.Current.CancellationToken)));

        refusal.StatusCode.ShouldBe(StatusCode.NotFound);
    }
}
