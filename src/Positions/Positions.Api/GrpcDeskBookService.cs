using System.Globalization;
using Grpc.Core;
using Positions.Contracts.Grpc;
using Positions.UseCases;

namespace Positions.Api;

public sealed class GrpcDeskBookService(ReadBookedTrades bookedTrades, IPositionBook positions) : DeskBookService.DeskBookServiceBase
{
    public override async Task StreamBookedTrades(StreamBookedTradesRequest request, IServerStreamWriter<StreamBookedTradesResponse> responseStream, ServerCallContext context)
    {
        if (request is not { ExecutedFrom: { } from, ExecutedBefore: { } before } || !ReadBookedTrades.IsReadable(from.ToDateTimeOffset(), before.ToDateTimeOffset()))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"A period of at most {ReadBookedTrades.LongestPeriod.TotalDays} days is required."));
        }

        await foreach (var trade in bookedTrades.ReadAsync(from.ToDateTimeOffset(), before.ToDateTimeOffset(), context.CancellationToken))
        {
            await responseStream.WriteAsync(
                new StreamBookedTradesResponse
                {
                    TradeId = trade.TradeId.ToString("D"),
                    UnderlyingSymbol = trade.UnderlyingSymbol,
                    DeskQuantity = trade.DeskQuantity.ToString(CultureInfo.InvariantCulture),
                    Price = trade.Price.ToString(CultureInfo.InvariantCulture),
                },
                context.CancellationToken);
        }
    }

    public override async Task StreamOpenPositions(StreamOpenPositionsRequest request, IServerStreamWriter<StreamOpenPositionsResponse> responseStream, ServerCallContext context)
    {
        foreach (var position in (await positions.ListAsync(null, context.CancellationToken)).Where(position => !position.IsFlat))
        {
            await responseStream.WriteAsync(
                new StreamOpenPositionsResponse
                {
                    OptionId = position.Option.OptionId.ToString("D"),
                    UnderlyingSymbol = position.Option.UnderlyingSymbol,
                    ExpiryDate = position.Option.ExpiryDate.ToString("O", CultureInfo.InvariantCulture),
                    NetQuantity = position.NetQuantity.ToString(CultureInfo.InvariantCulture),
                },
                context.CancellationToken);
        }
    }
}
