using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Adapters.Persistence;

public sealed class EntityFrameworkRequestArchive(RequestHistoryDbContext context) : IRequestArchive
{
    private const string UniqueViolation = "23505";
    private static readonly JsonSerializerOptions Columns = new(JsonSerializerDefaults.Web);

    public Task<bool> HasArchivedAsync(Guid requestId, CancellationToken cancellationToken) =>
        context.ArchivedRequests.AnyAsync(request => request.RequestId == requestId, cancellationToken);

    public async Task ArchiveAsync(ArchivedRequest request, CancellationToken cancellationToken)
    {
        context.ArchivedRequests.Add(ToRecord(request));
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            throw new RequestAlreadyArchivedException(request.RequestId);
        }
    }

    public async Task<IReadOnlyList<ArchivedRequest>> BrowseAsync(RequestHistoryQuery query, CancellationToken cancellationToken)
    {
        var requests = context.ArchivedRequests.AsNoTracking();
        if (query.ClientId is { } clientId)
        {
            requests = requests.Where(request => request.ClientId == clientId);
        }

        if (query.UnderlyingSymbol is { } underlyingSymbol)
        {
            requests = requests.Where(request => request.UnderlyingSymbol == underlyingSymbol);
        }

        if (query.SettledFrom?.ToUniversalTime() is { } settledFrom)
        {
            requests = requests.Where(request => request.SettledAt >= settledFrom);
        }

        if (query.SettledBefore?.ToUniversalTime() is { } settledBefore)
        {
            requests = requests.Where(request => request.SettledAt < settledBefore);
        }

        var records = await requests.OrderByDescending(request => request.SettledAt).ThenBy(request => request.RequestId).Take(query.Limit).ToListAsync(cancellationToken);
        return [.. records.Select(ToRequest)];
    }

    public async IAsyncEnumerable<ArchivedRequest> SettledBetweenAsync(DateTimeOffset from, DateTimeOffset before, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var start = from.ToUniversalTime();
        var end = before.ToUniversalTime();
        var records = context.ArchivedRequests.AsNoTracking()
            .Where(request => request.SettledAt >= start && request.SettledAt < end)
            .OrderBy(request => request.SettledAt)
            .ThenBy(request => request.RequestId)
            .AsAsyncEnumerable();
        await foreach (var record in records.WithCancellation(cancellationToken))
        {
            yield return ToRequest(record);
        }
    }

    private static ArchivedRequestRecord ToRecord(ArchivedRequest request) => new()
    {
        RequestId = request.RequestId,
        ClientId = request.ClientId,
        StrategyName = request.StrategyName,
        UnderlyingSymbol = request.UnderlyingSymbol,
        Quantity = request.Quantity,
        RequestedAt = request.RequestedAt,
        SettledAt = request.SettledAt,
        Outcome = request.Outcome.ToString(),
        TradeId = request.Trade?.TradeId,
        TradeSide = request.Trade?.ClientSide,
        TradePrice = request.Trade?.Price,
        ScreenMidAtTrade = request.Trade?.ScreenMidAtTrade,
        DeskDollarDeltaPerPackage = request.Trade?.DeskDollarDeltaPerPackage,
        LastBid = request.LastPrices?.Bid,
        LastAsk = request.LastPrices?.Ask,
        RejectionReason = request.RejectionReason,
        Legs = JsonSerializer.Serialize(request.Legs, Columns),
        Decisions = JsonSerializer.Serialize(request.Decisions, Columns),
        MarkOuts = JsonSerializer.Serialize(request.MarkOuts ?? [], Columns),
    };

    private static ArchivedRequest ToRequest(ArchivedRequestRecord record) =>
        new(
            record.RequestId,
            record.ClientId,
            record.StrategyName,
            JsonSerializer.Deserialize<ArchivedLeg[]>(record.Legs, Columns) ?? [],
            record.Quantity,
            record.RequestedAt,
            record.SettledAt,
            Enum.Parse<RequestOutcome>(record.Outcome),
            record.TradeId is { } tradeId ? new ArchivedTrade(tradeId, record.TradeSide ?? string.Empty, record.TradePrice ?? 0m, record.ScreenMidAtTrade, record.DeskDollarDeltaPerPackage) : null,
            record.RejectionReason,
            JsonSerializer.Deserialize<ArchivedDecision[]>(record.Decisions, Columns) ?? [],
            JsonSerializer.Deserialize<ArchivedMarkOut[]>(record.MarkOuts, Columns) ?? [],
            record.LastBid is null && record.LastAsk is null ? null : new ArchivedPrices(record.LastBid, record.LastAsk));
}
