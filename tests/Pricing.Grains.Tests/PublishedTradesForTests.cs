using System.Collections.Concurrent;
using System.Diagnostics;
using Messaging;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

public sealed class PublishedTradesForTests : IMessagePublisher
{
    public static readonly PublishedTradesForTests Shared = new();

    private readonly ConcurrentQueue<(string MessageId, TradeExecuted Trade)> trades = new();
    private readonly ConcurrentQueue<(string MessageId, QuoteRequestSettled Request)> settledRequests = new();
    private readonly ConcurrentDictionary<Guid, bool> archiveUnreachableFor = new();
    private readonly ConcurrentDictionary<string, ActivityTraceId?> traceOfMessage = new();
    private readonly ConcurrentDictionary<Guid, bool> unreachableFor = new();
    private readonly ConcurrentDictionary<Guid, TimeSpan> slowFor = new();
    private readonly ConcurrentDictionary<Guid, int> publishing = new();
    private readonly ConcurrentDictionary<Guid, int> mostConcurrentPublications = new();
    private readonly ConcurrentDictionary<Guid, int> attempts = new();

    public void MakeUnreachableFor(Guid requestId) => unreachableFor[requestId] = true;

    public void MakeTheArchiveUnreachableFor(Guid requestId) => archiveUnreachableFor[requestId] = true;

    public void MakeTheArchiveReachableFor(Guid requestId) => archiveUnreachableFor.TryRemove(requestId, out _);

    public IReadOnlyList<(string MessageId, QuoteRequestSettled Request)> SettledOf(Guid requestId) =>
        [.. settledRequests.Where(published => published.Request.RequestId == requestId)];

    public void MakeReachableFor(Guid requestId) => unreachableFor.TryRemove(requestId, out _);

    private readonly ConcurrentDictionary<Guid, TaskCompletionSource> heldFor = new();

    public void SlowDownFor(Guid requestId, TimeSpan delay) => slowFor[requestId] = delay;

    public void HoldFor(Guid requestId) => heldFor[requestId] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void ReleaseFor(Guid requestId)
    {
        if (heldFor.TryRemove(requestId, out var held))
        {
            held.TrySetResult();
        }
    }

    public int AttemptsFor(Guid requestId) => attempts.GetValueOrDefault(requestId);

    public int MostConcurrentPublicationsFor(Guid requestId) => mostConcurrentPublications.GetValueOrDefault(requestId);

    public ActivityTraceId? TraceOf(string messageId) => traceOfMessage.GetValueOrDefault(messageId);

    public IReadOnlyList<(string MessageId, TradeExecuted Trade)> Of(Guid requestId) =>
        [.. trades.Where(published => published.Trade.RequestId == requestId)];

    public ValueTask PublishAsync<TMessage>(Topic topic, string key, TMessage message, CancellationToken cancellationToken) =>
        PublishIdempotentlyAsync(topic, key, Guid.NewGuid().ToString(), message, cancellationToken);

    public async ValueTask PublishIdempotentlyAsync<TMessage>(Topic topic, string key, string messageId, TMessage message, CancellationToken cancellationToken)
    {
        if (message is QuoteRequestSettled settled && topic == QuotingTopics.RequestsSettled)
        {
            if (archiveUnreachableFor.ContainsKey(settled.RequestId))
            {
                throw new HttpRequestException("The broker is unreachable for this archive.");
            }

            settledRequests.Enqueue((messageId, settled));
            return;
        }

        if (message is not TradeExecuted trade || topic != QuotingTopics.TradesExecuted)
        {
            return;
        }

        attempts.AddOrUpdate(trade.RequestId, 1, (_, count) => count + 1);
        var concurrent = publishing.AddOrUpdate(trade.RequestId, 1, (_, count) => count + 1);
        mostConcurrentPublications.AddOrUpdate(trade.RequestId, concurrent, (_, most) => Math.Max(most, concurrent));
        try
        {
            if (heldFor.TryGetValue(trade.RequestId, out var held))
            {
                await held.Task.WaitAsync(cancellationToken);
            }

            if (slowFor.TryGetValue(trade.RequestId, out var delay))
            {
                await Task.Delay(delay, cancellationToken);
            }

            if (unreachableFor.ContainsKey(trade.RequestId))
            {
                throw new HttpRequestException("The broker is unreachable for this request.");
            }

            traceOfMessage[messageId] = Activity.Current?.TraceId;
            trades.Enqueue((messageId, trade));
        }
        finally
        {
            publishing.AddOrUpdate(trade.RequestId, 0, (_, count) => count - 1);
        }
    }
}
