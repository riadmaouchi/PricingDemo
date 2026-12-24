using Grpc.Core;
using MarketHistory.Contracts.Grpc;

namespace Pricing.Grains.Tests;

public sealed class RecordedMarketForTests : MarketHistoryService.MarketHistoryServiceClient
{
    public const string RecordedUnderlying = "RECORDEDCOIN";
    public const string BusyUnderlying = "BUSYCOIN";
    public const string UnreachableUnderlying = "UNREACHABLECOIN";
    public const decimal RecordedTimeWeightedPrice = 49_123.5m;
    public const decimal RecordedVolumeWeightedPrice = 49_000m;
    public const decimal RecordedVolumePerSecond = 2m;

    public override AsyncUnaryCall<GetPeriodBenchmarkResponse> GetPeriodBenchmarkAsync(GetPeriodBenchmarkRequest request, CallOptions options) =>
        request.UnderlyingSymbol switch
        {
            UnreachableUnderlying => throw new RpcException(new Status(StatusCode.Unavailable, "The market history is out of reach.")),
            RecordedUnderlying when request.Before.ToDateTimeOffset() > request.From.ToDateTimeOffset() =>
                Answered(new GetPeriodBenchmarkResponse { TimeWeightedPrice = RecordedTimeWeightedPrice.ToDecimalValue(), Ticks = 12 }),
            _ => Answered(new GetPeriodBenchmarkResponse { Ticks = 0 }),
        };

    public override AsyncServerStreamingCall<StreamSpotTicksResponse> StreamSpotTicks(StreamSpotTicksRequest request, CallOptions options)
    {
        if (request.UnderlyingSymbol == UnreachableUnderlying)
        {
            throw new RpcException(new Status(StatusCode.Unavailable, "The market history is out of reach."));
        }

        var ticks = new List<StreamSpotTicksResponse>();
        if (request.UnderlyingSymbol is RecordedUnderlying or BusyUnderlying)
        {
            var isBusy = request.UnderlyingSymbol == BusyUnderlying;
            for (var at = request.From.ToDateTimeOffset(); at < request.Before.ToDateTimeOffset(); at = at.AddMilliseconds(isBusy ? 400 : 30_000))
            {
                ticks.Add(new StreamSpotTicksResponse
                {
                    Tick = new RecordedSpotTick { UnderlyingSymbol = request.UnderlyingSymbol, Venue = "kraken", Price = (isBusy ? 100m + ticks.Count : RecordedTimeWeightedPrice).ToDecimalValue(), QuotedAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(at) },
                });
            }
        }

        return new AsyncServerStreamingCall<StreamSpotTicksResponse>(new Replayed<StreamSpotTicksResponse>(ticks), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
    }

    public override AsyncServerStreamingCall<StreamTradedSecondsResponse> StreamTradedSeconds(StreamTradedSecondsRequest request, CallOptions options)
    {
        if (request.UnderlyingSymbol == UnreachableUnderlying)
        {
            throw new RpcException(new Status(StatusCode.Unavailable, "The market history is out of reach."));
        }

        var seconds = new List<StreamTradedSecondsResponse>();
        if (request.UnderlyingSymbol == RecordedUnderlying)
        {
            for (var at = request.From.ToDateTimeOffset(); at < request.Before.ToDateTimeOffset(); at = at.AddSeconds(30))
            {
                seconds.Add(new StreamTradedSecondsResponse
                {
                    Second = new RecordedVenueSecond
                    {
                        UnderlyingSymbol = RecordedUnderlying,
                        Venue = "binance",
                        StartsAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(at),
                        Volume = RecordedVolumePerSecond.ToDecimalValue(),
                        VolumeWeightedPrice = RecordedVolumeWeightedPrice.ToDecimalValue(),
                    },
                });
            }
        }

        return new AsyncServerStreamingCall<StreamTradedSecondsResponse>(new Replayed<StreamTradedSecondsResponse>(seconds), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
    }

    public override AsyncUnaryCall<GetVolumeProfileResponse> GetVolumeProfileAsync(GetVolumeProfileRequest request, CallOptions options) =>
        request.UnderlyingSymbol switch
        {
            UnreachableUnderlying => throw new RpcException(new Status(StatusCode.Unavailable, "The market history is out of reach.")),
            RecordedUnderlying => Answered(new GetVolumeProfileResponse { Volumes = { Enumerable.Range(0, request.Buckets).Select(bucket => (bucket == 0 ? 3m : 1m).ToDecimalValue()) } }),
            _ => Answered(new GetVolumeProfileResponse { Volumes = { Enumerable.Repeat(0m.ToDecimalValue(), request.Buckets) } }),
        };

    private sealed class Replayed<T>(IReadOnlyList<T> items) : IAsyncStreamReader<T>
    {
        private int position = -1;

        public T Current => items[position];

        public Task<bool> MoveNext(CancellationToken cancellationToken) => Task.FromResult(++position < items.Count);
    }

    private static AsyncUnaryCall<TResponse> Answered<TResponse>(TResponse response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
}
