using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Logging;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Adapters;

public sealed partial class RecordedMarketBenchmarks(MarketHistoryService.MarketHistoryServiceClient? history, ILogger<RecordedMarketBenchmarks> logger) : IRecordedMarket
{
    public static readonly TimeSpan LongestReading = TimeSpan.FromDays(31);

    public async Task<decimal?> TimeWeightedPriceAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before)
    {
        if (history is null || before <= from)
        {
            return null;
        }

        var start = before - from > LongestReading ? before - LongestReading : from;
        try
        {
            var benchmark = await history.GetPeriodBenchmarkAsync(new GetPeriodBenchmarkRequest
            {
                UnderlyingSymbol = underlyingSymbol,
                From = Timestamp.FromDateTimeOffset(start),
                Before = Timestamp.FromDateTimeOffset(before),
            });
            return benchmark is { Ticks: > 0, TimeWeightedPrice: { } price } ? price.ToDecimal() : null;
        }
        catch (RpcException unanswered)
        {
            LogUnanswered(underlyingSymbol, unanswered.StatusCode);
            return null;
        }
    }

    public Task<IReadOnlyList<MarketSample>?> SpotSamplesAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        SamplesAsync(
            underlyingSymbol,
            from,
            before,
            recorded => recorded.StreamSpotTicks(
                new StreamSpotTicksRequest { UnderlyingSymbol = underlyingSymbol, From = Timestamp.FromDateTimeOffset(from), Before = Timestamp.FromDateTimeOffset(before), OnlyLastOfEachSecond = true },
                cancellationToken: cancellationToken),
            response => new MarketSample(response.Tick.QuotedAt.ToDateTimeOffset(), response.Tick.Price.ToDecimal(), 0m),
            KeepTheLastOfEachSecond,
            cancellationToken);

    public Task<IReadOnlyList<MarketSample>?> TradedSecondsAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        SamplesAsync(
            underlyingSymbol,
            from,
            before,
            recorded => recorded.StreamTradedSeconds(
                new StreamTradedSecondsRequest { UnderlyingSymbol = underlyingSymbol, From = Timestamp.FromDateTimeOffset(from), Before = Timestamp.FromDateTimeOffset(before) },
                cancellationToken: cancellationToken),
            response => new MarketSample(response.Second.StartsAt.ToDateTimeOffset(), response.Second.VolumeWeightedPrice.ToDecimal(), response.Second.Volume.ToDecimal()),
            (seconds, second) => seconds.Add(second),
            cancellationToken);

    public async Task<VolumeProfile?> VolumeProfileAsync(string underlyingSymbol, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        if (history is null || endsAt <= startsAt || endsAt - startsAt > LongestReading)
        {
            return null;
        }

        var buckets = VolumeProfile.BucketsOf(endsAt - startsAt);
        var days = await Task.WhenAll(VolumeProfile.SamePeriodOfTheDaysBefore(startsAt, endsAt).Select(day => VolumesAsync(history, underlyingSymbol, day.From, day.Before, buckets, cancellationToken)));
        return VolumeProfile.Summing([.. days.OfType<IReadOnlyList<decimal>>()]);
    }

    private async Task<IReadOnlyList<decimal>?> VolumesAsync(
        MarketHistoryService.MarketHistoryServiceClient recorded,
        string underlyingSymbol,
        DateTimeOffset from,
        DateTimeOffset before,
        int buckets,
        CancellationToken cancellationToken)
    {
        try
        {
            var day = await recorded.GetVolumeProfileAsync(
                new GetVolumeProfileRequest { UnderlyingSymbol = underlyingSymbol, From = Timestamp.FromDateTimeOffset(from), Before = Timestamp.FromDateTimeOffset(before), Buckets = buckets },
                cancellationToken: cancellationToken);
            return [.. day.Volumes.Select(volume => volume.ToDecimal())];
        }
        catch (RpcException unanswered)
        {
            LogUnanswered(underlyingSymbol, unanswered.StatusCode);
            return null;
        }
    }

    private async Task<IReadOnlyList<MarketSample>?> SamplesAsync<TResponse>(
        string underlyingSymbol,
        DateTimeOffset from,
        DateTimeOffset before,
        Func<MarketHistoryService.MarketHistoryServiceClient, AsyncServerStreamingCall<TResponse>> read,
        Func<TResponse, MarketSample> sampleOf,
        Action<List<MarketSample>, MarketSample> keep,
        CancellationToken cancellationToken)
    {
        if (history is null || before <= from || before - from > LongestReading)
        {
            return null;
        }

        try
        {
            using var call = read(history);
            var samples = new List<MarketSample>();
            while (await call.ResponseStream.MoveNext(cancellationToken))
            {
                keep(samples, sampleOf(call.ResponseStream.Current));
            }

            return samples;
        }
        catch (RpcException unanswered)
        {
            LogUnanswered(underlyingSymbol, unanswered.StatusCode);
            return null;
        }
    }

    private static void KeepTheLastOfEachSecond(List<MarketSample> samples, MarketSample sample)
    {
        if (samples.Count > 0 && SecondOf(samples[^1]) == SecondOf(sample))
        {
            samples[^1] = sample;
            return;
        }

        samples.Add(sample);
    }

    private static long SecondOf(MarketSample sample) => sample.At.UtcTicks / TimeSpan.TicksPerSecond;

    [LoggerMessage(Level = LogLevel.Warning, Message = "The market history gave no benchmark of {Underlying} ({Status}); the hedge order keeps its own samples")]
    private partial void LogUnanswered(string underlying, StatusCode status);
}
