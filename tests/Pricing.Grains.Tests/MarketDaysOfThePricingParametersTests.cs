using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using PricingParameters.Contracts.Grpc;
using Quoting.Adapters;
using Quoting.Entities;

namespace Pricing.Grains.Tests;

public sealed class MarketDaysOfThePricingParametersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    private sealed class ParametersForTests(bool isReachable) : UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient
    {
        public (string UnderlyingSymbol, DateTime? Deadline) Asked { get; private set; }

        public override AsyncUnaryCall<ListDailyMarketsResponse> ListDailyMarketsAsync(ListDailyMarketsRequest request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default)
        {
            Asked = (request.UnderlyingSymbol, deadline);
            return isReachable
                ? new AsyncUnaryCall<ListDailyMarketsResponse>(
                    Task.FromResult(new ListDailyMarketsResponse { Days = { new DailyMarket { Day = "2026-12-04", Price = 60_000, ImpliedVolatility = 0.5 } } }),
                    Task.FromResult(new Metadata()),
                    () => Status.DefaultSuccess,
                    () => [],
                    () => { })
                : throw new RpcException(new Status(StatusCode.Unavailable, "The pricing parameters are out of reach."));
        }
    }

    private static MarketDaysOfThePricingParameters With(UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient? parameters) =>
        new(parameters, new FakeTimeProvider(Now), NullLogger<MarketDaysOfThePricingParameters>.Instance);

    [Fact]
    public async Task Each_day_is_read_with_its_volatility_in_points_within_a_deadline()
    {
        var parameters = new ParametersForTests(isReachable: true);

        (await With(parameters).FinishedDaysOfAsync("BTC")).ShouldBe([new MarketDay(new DateOnly(2026, 12, 4), 60_000, 50)]);
        parameters.Asked.ShouldBe(("BTC", Now.UtcDateTime.Add(MarketDaysOfThePricingParameters.CallDeadline)));
    }

    [Fact]
    public async Task No_day_is_known_when_the_service_is_out_of_reach_or_not_configured()
    {
        (await With(new ParametersForTests(isReachable: false)).FinishedDaysOfAsync("BTC")).ShouldBeEmpty();
        (await With(null).FinishedDaysOfAsync("BTC")).ShouldBeEmpty();
    }
}
