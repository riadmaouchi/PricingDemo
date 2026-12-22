using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MarketHistory.Contracts.Grpc;
using MarketHistory.UseCases;

namespace MarketHistory.Recorder;

public sealed class GrpcMarketHistoryService(ReadMarketHistory reading) : MarketHistoryService.MarketHistoryServiceBase
{
    public override async Task StreamSpotTicks(StreamSpotTicksRequest request, IServerStreamWriter<StreamSpotTicksResponse> responseStream, ServerCallContext context)
    {
        var ticks = await ReadAsync(() => reading.SpotTicksAsync(request.UnderlyingSymbol, PeriodStart(request.From), PeriodStart(request.Before), context.CancellationToken));
        foreach (var tick in ticks)
        {
            await responseStream.WriteAsync(
                new StreamSpotTicksResponse
                {
                    Tick = new RecordedSpotTick
                    {
                        UnderlyingSymbol = tick.UnderlyingSymbol,
                        Venue = tick.Venue,
                        Price = tick.Price.ToDecimalValue(),
                        QuotedAt = Timestamp.FromDateTimeOffset(tick.QuotedAt),
                    },
                },
                context.CancellationToken);
        }
    }

    public override async Task<GetPeriodBenchmarkResponse> GetPeriodBenchmark(GetPeriodBenchmarkRequest request, ServerCallContext context)
    {
        var benchmark = await ReadAsync(() => reading.BenchmarkAsync(request.UnderlyingSymbol, PeriodStart(request.From), PeriodStart(request.Before), context.CancellationToken));
        return new GetPeriodBenchmarkResponse { TimeWeightedPrice = benchmark.TimeWeightedPrice?.ToDecimalValue(), Ticks = benchmark.Ticks };
    }

    private static DateTimeOffset PeriodStart(Timestamp? instant) =>
        instant?.ToDateTimeOffset() ?? throw new RpcException(new Status(StatusCode.InvalidArgument, "Both ends of the period are required."));

    private static async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        try
        {
            return await read();
        }
        catch (HistoryPeriodRefusedException refused)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, refused.Message));
        }
    }
}
