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
    private DateTimeOffset nextPurgeAt;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollingInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await DispatchPendingBatchAsync(stoppingToken);
                await PurgeWhenDueAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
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

    public async Task<int> PurgeDispatchedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dispatchedBefore = timeProvider.GetUtcNow() - options.Value.DispatchedRetention;
        return await scope.ServiceProvider.GetRequiredService<TDbContext>()
            .Set<OutboxMessage>()
            .Where(message => message.DispatchedAt < dispatchedBefore)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private async Task PurgeWhenDueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (now < nextPurgeAt)
        {
            return;
        }

        nextPurgeAt = now + options.Value.PurgeInterval;
        await PurgeDispatchedAsync(cancellationToken);
    }

    private static string PendingMessagesLockedFor(TDbContext dbContext) =>
        PendingMessagesLocked.Replace("{table}", QualifiedOutboxTableName(dbContext), StringComparison.Ordinal);

    private const string PendingMessagesLocked = "SELECT * FROM {table} WHERE dispatched_at IS NULL AND (next_attempt_at IS NULL OR next_attempt_at <= {0}) ORDER BY occurred_at LIMIT {1} FOR UPDATE SKIP LOCKED";

    private async Task<int> DispatchPendingBatchInTransactionAsync(TDbContext dbContext, CancellationToken cancellationToken)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var pendingMessages = await dbContext.Set<OutboxMessage>()
            .FromSqlRaw(PendingMessagesLockedFor(dbContext), timeProvider.GetUtcNow(), options.Value.BatchSize)
            .ToListAsync(cancellationToken);

        var dispatched = await OutboxBatch.SendAsync(pendingMessages, transport, timeProvider, ReportPostponement, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return dispatched;
    }

    private void ReportPostponement(OutboxMessage message, Exception exception)
    {
        OutboxDeliveries.CountPostponed(message);
        LogMessagePostponed(exception, message.MessageKey, message.TopicName, message.FailedAttempts, message.NextAttemptAt);
    }

    private static string QualifiedOutboxTableName(TDbContext dbContext)
    {
        var outboxEntity = dbContext.Model.FindEntityType(typeof(OutboxMessage))
            ?? throw new InvalidOperationException($"{typeof(TDbContext).Name} does not map the outbox.");
        var schema = outboxEntity.GetSchema();
        var table = outboxEntity.GetTableName();
        return schema is null ? $"\"{table}\"" : $"\"{schema}\".\"{table}\"";
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {Key} for {Topic} was not taken by the broker after {Attempts} attempts, next attempt at {NextAttemptAt}")]
    private partial void LogMessagePostponed(Exception exception, string key, string topic, int attempts, DateTimeOffset? nextAttemptAt);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox dispatch failed")]
    private partial void LogDispatchFailed(Exception exception);
}
