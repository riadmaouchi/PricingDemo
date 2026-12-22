using Grpc.Core;
using MarketHistory.Contracts.Grpc;

namespace Pricing.Grains.Tests;

public sealed class RecordedMarketForTests : MarketHistoryService.MarketHistoryServiceClient
{
    public const string RecordedUnderlying = "RECORDEDCOIN";
    public const string UnreachableUnderlying = "UNREACHABLECOIN";
    public const decimal RecordedTimeWeightedPrice = 49_123.5m;

    public override AsyncUnaryCall<GetPeriodBenchmarkResponse> GetPeriodBenchmarkAsync(GetPeriodBenchmarkRequest request, CallOptions options) =>
        request.UnderlyingSymbol switch
        {
            UnreachableUnderlying => throw new RpcException(new Status(StatusCode.Unavailable, "The market history is out of reach.")),
            RecordedUnderlying when request.Before.ToDateTimeOffset() > request.From.ToDateTimeOffset() =>
                Answered(new GetPeriodBenchmarkResponse { TimeWeightedPrice = RecordedTimeWeightedPrice.ToDecimalValue(), Ticks = 12 }),
            _ => Answered(new GetPeriodBenchmarkResponse { Ticks = 0 }),
        };

    private static AsyncUnaryCall<GetPeriodBenchmarkResponse> Answered(GetPeriodBenchmarkResponse response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
}
