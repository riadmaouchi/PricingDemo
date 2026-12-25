using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Quoting.Entities;
using Quoting.UseCases;
using RequestHistory.Contracts.Grpc;

namespace Quoting.Adapters;

public sealed partial class RecordedRequestsOfTheHistory(RequestHistoryService.RequestHistoryServiceClient? history, ILogger<RecordedRequestsOfTheHistory> logger) : IRecordedRequests
{
    public async Task<IReadOnlyList<RecordedRequest>?> SettledBetweenAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        if (history is null)
        {
            return null;
        }

        try
        {
            using var call = history.StreamSettledRequests(
                new StreamSettledRequestsRequest { UnderlyingSymbol = underlyingSymbol, From = Timestamp.FromDateTimeOffset(from), Before = Timestamp.FromDateTimeOffset(before) },
                cancellationToken: cancellationToken);
            return await call.ResponseStream.ReadAllAsync(cancellationToken).Select(response => RequestOf(response.Request)).ToListAsync(cancellationToken);
        }
        catch (RpcException unanswered)
        {
            LogUnanswered(underlyingSymbol, unanswered.StatusCode);
            return null;
        }
    }

    public static RecordedRequest RequestOf(SettledRequest settled) =>
        new(
            Guid.Parse(settled.RequestId),
            settled.ClientId,
            settled.Legs.Count == 1 ? QuotedStrategy.OfOneOption(OptionOf(settled.Legs[0])) : QuotedStrategy.Of(settled.StrategyName, [.. settled.Legs.Select(LegOf)]),
            settled.Quantity.ToDecimal(),
            settled.RequestedAt.ToDateTimeOffset(),
            settled.Trade is { } trade ? new RecordedTrade(SideOf(trade.ClientSide), trade.Price.ToDecimal()) : null);

    private static StrategyLeg LegOf(SettledLeg leg) => new(OptionOf(leg), leg.Ratio, SideOf(leg.Direction));

    private static QuotedOption OptionOf(SettledLeg leg) =>
        new(
            Guid.Parse(leg.OptionId),
            leg.UnderlyingSymbol,
            DateOnly.ParseExact(leg.ExpiryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            leg.Strike.ToDecimal(),
            System.Enum.Parse<QuotedRight>(leg.Right));

    private static ClientSide SideOf(string side) => System.Enum.Parse<ClientSide>(side);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The request history gave no settled request of {Underlying} ({Status})")]
    private partial void LogUnanswered(string underlying, StatusCode status);
}
