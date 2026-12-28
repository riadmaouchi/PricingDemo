using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MarketHistory.Contracts.Grpc;
using MarketHistory.UseCases;

namespace MarketHistory.Recorder;

public sealed class GrpcMarketHistoryService(ReadMarketHistory reading) : MarketHistoryService.MarketHistoryServiceBase
{
    public override async Task StreamSpotTicks(StreamSpotTicksRequest request, IServerStreamWriter<StreamSpotTicksResponse> responseStream, ServerCallContext context)
    {
        var ticks = await ReadAsync(() => SpotTicksOfAsync(request, context.CancellationToken));
        await foreach (var tick in ticks.WithCancellation(context.CancellationToken))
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

    private async Task<IAsyncEnumerable<Entities.RecordedSpotTick>> SpotTicksOfAsync(StreamSpotTicksRequest request, CancellationToken cancellationToken)
    {
        var (from, before) = (PeriodStart(request.From), PeriodStart(request.Before));
        return request.OnlyLastOfEachSecond
            ? reading.LastSpotTickOfEachSecondAsync(request.UnderlyingSymbol, from, before, cancellationToken)
            : (await reading.SpotTicksAsync(request.UnderlyingSymbol, from, before, cancellationToken)).ToAsyncEnumerable();
    }

    public override async Task StreamTradedSeconds(StreamTradedSecondsRequest request, IServerStreamWriter<StreamTradedSecondsResponse> responseStream, ServerCallContext context)
    {
        var seconds = await ReadAsync(() => reading.TradedSecondsAsync(request.UnderlyingSymbol, PeriodStart(request.From), PeriodStart(request.Before), context.CancellationToken));
        foreach (var second in seconds)
        {
            await responseStream.WriteAsync(
                new StreamTradedSecondsResponse
                {
                    Second = new RecordedVenueSecond
                    {
                        UnderlyingSymbol = second.UnderlyingSymbol,
                        Venue = second.Venue,
                        StartsAt = Timestamp.FromDateTimeOffset(second.StartsAt),
                        Volume = second.Volume.ToDecimalValue(),
                        Low = second.Low.ToDecimalValue(),
                        High = second.High.ToDecimalValue(),
                        VolumeWeightedPrice = second.VolumeWeightedPrice.ToDecimalValue(),
                        TradeCount = second.TradeCount,
                    },
                },
                context.CancellationToken);
        }
    }

    public override async Task StreamOptionChainQuotes(StreamOptionChainQuotesRequest request, IServerStreamWriter<StreamOptionChainQuotesResponse> responseStream, ServerCallContext context)
    {
        var samples = await ReadAsync(() => Task.FromResult(reading.OptionChainSamplesAsync(
            request.UnderlyingSymbol,
            ExpiryDateOf(request.ExpiryDate),
            PeriodStart(request.From),
            PeriodStart(request.Before),
            context.CancellationToken)));
        await foreach (var sample in samples.WithCancellation(context.CancellationToken))
        {
            await responseStream.WriteAsync(new StreamOptionChainQuotesResponse { Sample = SampleOf(sample) }, context.CancellationToken);
        }
    }

    private static RecordedOptionSample SampleOf(Entities.RecordedOptionQuote quote)
    {
        var sample = new RecordedOptionSample
        {
            Venue = quote.Venue,
            VenueSymbol = quote.VenueSymbol,
            Strike = quote.Strike.ToDecimalValue(),
            Right = quote.Right,
            BidPrice = quote.BidPrice?.ToDecimalValue(),
            AskPrice = quote.AskPrice?.ToDecimalValue(),
            MarkPrice = quote.MarkPrice?.ToDecimalValue(),
            SampledAt = Timestamp.FromDateTimeOffset(quote.SampledAt),
            BidAmount = quote.BidAmount?.ToDecimalValue(),
            AskAmount = quote.AskAmount?.ToDecimalValue(),
            Forward = quote.Forward is { } forward
                ? new RecordedForwardPrice { Price = forward.Price.ToDecimalValue(), IndexPrice = forward.IndexPrice.ToDecimalValue(), IsFuturesPrice = forward.IsFuturesPrice }
                : null,
        };
        if (quote.MarkImpliedVolatility is { } volatility)
        {
            sample.MarkImpliedVolatility = volatility;
        }

        return sample;
    }

    public override async Task<ListOptionMidsResponse> ListOptionMids(ListOptionMidsRequest request, ServerCallContext context)
    {
        var at = request.At?.ToDateTimeOffset() ?? throw new RpcException(new Status(StatusCode.InvalidArgument, "The instant of the prices is required."));
        var mids = await reading.OptionMidsAsync(request.UnderlyingSymbol, ExpiryDateOf(request.ExpiryDate), at, context.CancellationToken);
        return new ListOptionMidsResponse
        {
            Mids = { mids.Select(mid => new RecordedOptionMid { Strike = mid.Strike.ToDecimalValue(), Right = mid.Right, Price = mid.Price.ToDecimalValue(), Venues = mid.Venues }) },
        };
    }

    public override async Task<GetVolumeProfileResponse> GetVolumeProfile(GetVolumeProfileRequest request, ServerCallContext context)
    {
        var volumes = await ReadAsync(() => reading.VolumeProfileAsync(request.UnderlyingSymbol, PeriodStart(request.From), PeriodStart(request.Before), request.Buckets, context.CancellationToken));
        return new GetVolumeProfileResponse { Volumes = { volumes.Select(volume => volume.ToDecimalValue()) } };
    }

    public override async Task<GetPeriodBenchmarkResponse> GetPeriodBenchmark(GetPeriodBenchmarkRequest request, ServerCallContext context)
    {
        var benchmark = await ReadAsync(() => reading.BenchmarkAsync(request.UnderlyingSymbol, PeriodStart(request.From), PeriodStart(request.Before), context.CancellationToken));
        return new GetPeriodBenchmarkResponse { TimeWeightedPrice = benchmark.TimeWeightedPrice?.ToDecimalValue(), Ticks = benchmark.Ticks };
    }

    private static DateOnly ExpiryDateOf(string expiryDate) =>
        DateOnly.TryParseExact(expiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiry)
            ? expiry
            : throw new RpcException(new Status(StatusCode.InvalidArgument, "The expiry date is required, written yyyy-MM-dd."));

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
