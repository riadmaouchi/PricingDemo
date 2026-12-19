using RequestHistory.Entities;

namespace RequestHistory.UseCases;

public interface IRequestArchive
{
    Task<bool> HasArchivedAsync(Guid requestId, CancellationToken cancellationToken);

    Task ArchiveAsync(ArchivedRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<ArchivedRequest>> BrowseAsync(RequestHistoryQuery query, CancellationToken cancellationToken);

    IAsyncEnumerable<ArchivedRequest> SettledBetweenAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);
}

public sealed class RequestAlreadyArchivedException(Guid requestId) : Exception($"Request {requestId} is already archived.");

public sealed record RequestHistoryQuery(string? ClientId, string? UnderlyingSymbol, DateTimeOffset? SettledFrom, DateTimeOffset? SettledBefore, int Limit)
{
    public const int DefaultLimit = 100;
    public const int MaximumLimit = 500;

    public static RequestHistoryQuery Of(string? clientId, string? underlyingSymbol, DateTimeOffset? settledFrom, DateTimeOffset? settledBefore, int? limit) =>
        new(
            string.IsNullOrWhiteSpace(clientId) ? null : clientId.Trim(),
            string.IsNullOrWhiteSpace(underlyingSymbol) ? null : underlyingSymbol.Trim().ToUpperInvariant(),
            settledFrom,
            settledBefore,
            Math.Clamp(limit ?? DefaultLimit, 1, MaximumLimit));
}
