using System.Buffers;
using System.Collections.Concurrent;
using Orleans.Journaling;

namespace Pricing.Grains.Tests;

public sealed class JournalOutagesForTests(IJournalStorageProvider journals) : IJournalStorageProvider
{
    private readonly ConcurrentDictionary<Guid, Exception> unwritable = new();
    private readonly ConcurrentDictionary<Guid, HeldStore> held = new();
    private readonly ConcurrentDictionary<Guid, bool> failingOnce = new();
    private readonly ConcurrentDictionary<Guid, bool> answerLostOnce = new();

    public void MakeUnwritableFor(Guid requestId, Exception? outage = null) => unwritable[requestId] = outage ?? new IOException("The journal store is unreachable.");

    public void MakeWritableFor(Guid requestId) => unwritable.TryRemove(requestId, out _);

    public void FailTheNextWriteOf(Guid requestId) => failingOnce[requestId] = true;

    public void LoseTheAnswerOfTheNextWriteOf(Guid requestId) => answerLostOnce[requestId] = true;

    public HeldStore HoldWritesOf(Guid requestId) => held[requestId] = new HeldStore();

    private async ValueTask WriteAsync(string journal, Func<ValueTask> write)
    {
        if (held.FirstOrDefault(request => IsOf(journal, request.Key)).Value is { } writes)
        {
            await writes.PassAsync();
        }

        if (unwritable.FirstOrDefault(request => IsOf(journal, request.Key)).Value is { } outage)
        {
            throw outage;
        }

        if (failingOnce.Keys.Any(requestId => IsOf(journal, requestId) && failingOnce.TryRemove(requestId, out _)))
        {
            throw new IOException("The journal store is unreachable.");
        }

        await write();
        if (answerLostOnce.Keys.Any(requestId => IsOf(journal, requestId) && answerLostOnce.TryRemove(requestId, out _)))
        {
            throw new IOException("The connection to the store was cut before its answer.");
        }
    }

    public IJournalStorage CreateStorage(JournalId journalId) => new Journal(journals.CreateStorage(journalId), journalId.ToString(), this);

    private static bool IsOf(string journal, Guid requestId) =>
        journal.Contains(requestId.ToString("N"), StringComparison.OrdinalIgnoreCase) || journal.Contains(requestId.ToString(), StringComparison.OrdinalIgnoreCase);

    private sealed class Journal(IJournalStorage journal, string name, JournalOutagesForTests outages) : IJournalStorage
    {
        public ValueTask AppendAsync(ReadOnlySequence<byte> value, CancellationToken cancellationToken) =>
            outages.WriteAsync(name, () => journal.AppendAsync(value, cancellationToken));

        public ValueTask ReplaceAsync(ReadOnlySequence<byte> value, CancellationToken cancellationToken) =>
            outages.WriteAsync(name, () => journal.ReplaceAsync(value, cancellationToken));

        public bool IsCompactionRequested => journal.IsCompactionRequested;

        public ValueTask DeleteAsync(CancellationToken cancellationToken) => journal.DeleteAsync(cancellationToken);

        public ValueTask ReadAsync(IJournalStorageConsumer consumer, CancellationToken cancellationToken) => journal.ReadAsync(consumer, cancellationToken);

        public ValueTask<bool> CreateIfNotExistsAsync(IReadOnlyDictionary<string, string>? metadata, CancellationToken cancellationToken) => journal.CreateIfNotExistsAsync(metadata, cancellationToken);

        public ValueTask<IJournalMetadata?> GetMetadataAsync(CancellationToken cancellationToken) => journal.GetMetadataAsync(cancellationToken);

        public ValueTask<IJournalMetadata?> UpdateMetadataAsync(IReadOnlyDictionary<string, string>? metadata, IEnumerable<string>? removedKeys, string? etag, CancellationToken cancellationToken) =>
            journal.UpdateMetadataAsync(metadata, removedKeys, etag, cancellationToken);
    }
}
