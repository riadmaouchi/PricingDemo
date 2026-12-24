using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Logging;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed partial class RecordedMarketBenchmarks(MarketHistoryService.MarketHistoryServiceClient? history, ILogger<RecordedMarketBenchmarks> logger)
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
                new StreamSpotTicksRequest { UnderlyingSymbol = underlyingSymbol, From = Timestamp.FromDateTimeOffset(from), Before = Timestamp.FromDateTimeOffset(before) },
                cancellationToken: cancellationToken),
            response => new MarketSample(response.Tick.QuotedAt.ToDateTimeOffset(), response.Tick.Price.ToDecimal(), 0m),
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
            cancellationToken);

    private async Task<IReadOnlyList<MarketSample>?> SamplesAsync<TResponse>(
        string underlyingSymbol,
        DateTimeOffset from,
        DateTimeOffset before,
        Func<MarketHistoryService.MarketHistoryServiceClient, AsyncServerStreamingCall<TResponse>> read,
        Func<TResponse, MarketSample> sampleOf,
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
                samples.Add(sampleOf(call.ResponseStream.Current));
            }

            return samples;
        }
        catch (RpcException unanswered)
        {
            LogUnanswered(underlyingSymbol, unanswered.StatusCode);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The market history gave no benchmark of {Underlying} ({Status}); the hedge order keeps its own samples")]
    private partial void LogUnanswered(string underlying, StatusCode status);
}
