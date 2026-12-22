using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MarketHistory.Contracts.Grpc;
using Microsoft.Extensions.Logging;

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

    [LoggerMessage(Level = LogLevel.Warning, Message = "The market history gave no benchmark of {Underlying} ({Status}); the hedge order keeps its own samples")]
    private partial void LogUnanswered(string underlying, StatusCode status);
}
