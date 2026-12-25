using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using RequestHistory.Contracts.Grpc;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Api;

public sealed class GrpcRequestHistoryService(ReadSettledRequests reading) : RequestHistoryService.RequestHistoryServiceBase
{
    public override async Task StreamSettledRequests(StreamSettledRequestsRequest request, IServerStreamWriter<StreamSettledRequestsResponse> responseStream, ServerCallContext context)
    {
        var settled = request is { From: { } from, Before: { } before }
            ? reading.OfUnderlyingBetween(request.UnderlyingSymbol, from.ToDateTimeOffset(), before.ToDateTimeOffset(), context.CancellationToken)
            : null;
        if (settled is null)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                string.Create(CultureInfo.InvariantCulture, $"An underlying and a period of at most {ReadSettledRequests.LongestPeriod.TotalDays} days are required.")));
        }

        await foreach (var archived in settled.WithCancellation(context.CancellationToken))
        {
            await responseStream.WriteAsync(new StreamSettledRequestsResponse { Request = SettledRequestOf(archived) }, context.CancellationToken);
        }
    }

    private static SettledRequest SettledRequestOf(ArchivedRequest archived) =>
        new()
        {
            RequestId = archived.RequestId.ToString(),
            ClientId = archived.ClientId,
            StrategyName = archived.StrategyName,
            Legs = { archived.Legs.Select(LegOf) },
            Quantity = archived.Quantity.ToDecimalValue(),
            RequestedAt = Timestamp.FromDateTimeOffset(archived.RequestedAt),
            SettledAt = Timestamp.FromDateTimeOffset(archived.SettledAt),
            Outcome = archived.Outcome.ToString(),
            Trade = archived.Trade is { } trade
                ? new SettledTrade { TradeId = trade.TradeId.ToString(), ClientSide = trade.ClientSide, Price = trade.Price.ToDecimalValue() }
                : null,
        };

    private static SettledLeg LegOf(ArchivedLeg leg) =>
        new()
        {
            OptionId = leg.OptionId.ToString(),
            UnderlyingSymbol = leg.UnderlyingSymbol,
            ExpiryDate = leg.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Strike = leg.Strike.ToDecimalValue(),
            Right = leg.Right,
            Ratio = leg.Ratio,
            Direction = leg.Direction,
        };
}
