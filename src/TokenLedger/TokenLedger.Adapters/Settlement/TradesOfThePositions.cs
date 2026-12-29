using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Instruments.Contracts.Products;
using InternalServices;
using Positions.Contracts.Grpc;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed class TradesOfThePositions(DeskBookService.DeskBookServiceClient positions, InternalServiceAddresses addresses, TimeProvider timeProvider) : ITradesOfTheBook
{
    public async Task<IReadOnlyList<DeskTrade>> ListAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        using var call = positions.StreamBookedTrades(
            new StreamBookedTradesRequest { ExecutedFrom = from.ToTimestamp(), ExecutedBefore = before.ToTimestamp() },
            new CallOptions(deadline: timeProvider.GetUtcNow().UtcDateTime + addresses.CallDeadline, cancellationToken: cancellationToken));
        return await call.ResponseStream.ReadAllAsync(cancellationToken).Select(ToDeskTrade).ToListAsync(cancellationToken);
    }

    public static DeskTrade ToDeskTrade(StreamBookedTradesResponse booked)
    {
        var deskQuantity = decimal.Parse(booked.DeskQuantity, CultureInfo.InvariantCulture);
        var dollarsPerUnit = decimal.Parse(booked.Price, CultureInfo.InvariantCulture) * OptionProducts.Of(booked.UnderlyingSymbol).ContractMultiplier;
        return new DeskTrade(Guid.Parse(booked.TradeId), deskQuantity, TradeSettlement.PremiumOf(Math.Abs(deskQuantity), dollarsPerUnit));
    }
}
