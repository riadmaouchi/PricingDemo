using Quoting.Entities;

namespace Quoting.UseCases;

public sealed record RecordedTrade(ClientSide Side, decimal Price);

public sealed record RecordedRequest(
    Guid RequestId,
    string ClientId,
    QuotedStrategy Strategy,
    decimal Quantity,
    DateTimeOffset RequestedAt,
    RecordedTrade? Trade);

public interface IRecordedRequests
{
    Task<IReadOnlyList<RecordedRequest>?> SettledBetweenAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);
}

public interface IRecordedValuations
{
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<PricedInstant>>?> OfOptionsAsync(
        string underlyingSymbol,
        DateOnly expiryDate,
        IReadOnlySet<Guid> optionIds,
        ReplayedPeriod period,
        CancellationToken cancellationToken);
}
