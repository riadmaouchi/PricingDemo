using System.Globalization;
using Grpc.Core;
using Positions.Contracts.Grpc;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Adapters;

public sealed class OpenPositionsOfTheDeskBook(DeskBookService.DeskBookServiceClient deskBook, IContractMultipliers multipliers, TimeProvider timeProvider) : IPositionsOfTheBook
{
    private static readonly TimeSpan CallDeadline = TimeSpan.FromSeconds(10);

    public async Task<IReadOnlyList<BookedOption>> ListOpenAsync(CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(CallDeadline, timeProvider);
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using var call = deskBook.StreamOpenPositions(new StreamOpenPositionsRequest(), cancellationToken: reading.Token);
        return await call.ResponseStream.ReadAllAsync(reading.Token).Select(ToBookedOption).ToListAsync(reading.Token);
    }

    private BookedOption ToBookedOption(StreamOpenPositionsResponse position) => new(
        Guid.Parse(position.OptionId),
        position.UnderlyingSymbol,
        DateOnly.ParseExact(position.ExpiryDate, "O", CultureInfo.InvariantCulture),
        decimal.Parse(position.NetQuantity, CultureInfo.InvariantCulture) * multipliers.Of(position.UnderlyingSymbol));
}
