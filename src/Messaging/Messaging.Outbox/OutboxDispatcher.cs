using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Messaging.Outbox;

public sealed partial class OutboxDispatcher<TDbContext>(
    IServiceScopeFactory scopeFactory,
    IMessageTransport transport,
    TimeProvider timeProvider,
    IOptions<OutboxDispatcherOptions> options,
    ILogger<OutboxDispatcher<TDbContext>> logger) : BackgroundService
    where TDbContext : DbContext
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollingInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await DispatchPendingBatchAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogDispatchFailed(exception);
            }
        }
    }

    public async Task<int> DispatchPendingBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TDbContext>();
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(
            dbContext,
            DispatchPendingBatchInTransactionAsync,
            cancellationToken);
    }

    private static string PendingMessagesLockedFor(TDbContext dbContext) =>
        PendingMessagesLocked.Replace("{table}", QualifiedOutboxTableName(dbContext), StringComparison.Ordinal);

    private const string PendingMessagesLocked = "SELECT * FROM {table} WHERE dispatched_at IS NULL ORDER BY occurred_at LIMIT {0} FOR UPDATE SKIP LOCKED";

    private async Task<int> DispatchPendingBatchInTransactionAsync(TDbContext dbContext, CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var pendingMessages = await dbContext.Set<OutboxMessage>()
            .FromSqlRaw(PendingMessagesLockedFor(dbContext), options.Value.BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var pendingMessage in pendingMessages)
        {
            await transport.SendAsync(ToOutgoingMessage(pendingMessage), cancellationToken);
            pendingMessage.DispatchedAt = timeProvider.GetUtcNow();
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return pendingMessages.Count;
    }

    private static string QualifiedOutboxTableName(TDbContext dbContext)
    {
        var outboxEntity = dbContext.Model.FindEntityType(typeof(OutboxMessage))
            ?? throw new InvalidOperationException($"{typeof(TDbContext).Name} does not map the outbox.");
        var schema = outboxEntity.GetSchema();
        var table = outboxEntity.GetTableName();
        return schema is null ? $"\"{table}\"" : $"\"{schema}\".\"{table}\"";
    }

    private static OutgoingMessage ToOutgoingMessage(OutboxMessage message) =>
        new(
            new Topic(message.TopicName, message.Guarantee),
            message.MessageKey,
            message.Id.ToString(),
            message.Payload,
            message.Headers);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox dispatch failed")]
    private partial void LogDispatchFailed(Exception exception);
}
