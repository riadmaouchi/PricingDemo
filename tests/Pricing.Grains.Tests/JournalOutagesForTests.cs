using System.Buffers;
using System.Collections.Concurrent;
using Orleans.Journaling;

namespace Pricing.Grains.Tests;

public sealed class JournalOutagesForTests(IJournalStorageProvider journals) : IJournalStorageProvider
{
    private readonly ConcurrentDictionary<Guid, bool> unwritable = new();

    public void MakeUnwritableFor(Guid requestId) => unwritable[requestId] = true;

    public void MakeWritableFor(Guid requestId) => unwritable.TryRemove(requestId, out _);

    public IJournalStorage CreateStorage(JournalId journalId) => new Journal(journals.CreateStorage(journalId), journalId.ToString(), this);

    private bool IsUnwritable(string journal) =>
        unwritable.Keys.Any(requestId => journal.Contains(requestId.ToString("N"), StringComparison.OrdinalIgnoreCase) || journal.Contains(requestId.ToString(), StringComparison.OrdinalIgnoreCase));

    private sealed class Journal(IJournalStorage journal, string name, JournalOutagesForTests outages) : IJournalStorage
    {
        public ValueTask AppendAsync(ReadOnlySequence<byte> value, CancellationToken cancellationToken) =>
            outages.IsUnwritable(name) ? ValueTask.FromException(new IOException("The journal store is unreachable.")) : journal.AppendAsync(value, cancellationToken);

        public ValueTask ReplaceAsync(ReadOnlySequence<byte> value, CancellationToken cancellationToken) =>
            outages.IsUnwritable(name) ? ValueTask.FromException(new IOException("The journal store is unreachable.")) : journal.ReplaceAsync(value, cancellationToken);

        public bool IsCompactionRequested => journal.IsCompactionRequested;

        public ValueTask DeleteAsync(CancellationToken cancellationToken) => journal.DeleteAsync(cancellationToken);

        public ValueTask ReadAsync(IJournalStorageConsumer consumer, CancellationToken cancellationToken) => journal.ReadAsync(consumer, cancellationToken);

        public ValueTask<bool> CreateIfNotExistsAsync(IReadOnlyDictionary<string, string>? metadata, CancellationToken cancellationToken) => journal.CreateIfNotExistsAsync(metadata, cancellationToken);

        public ValueTask<IJournalMetadata?> GetMetadataAsync(CancellationToken cancellationToken) => journal.GetMetadataAsync(cancellationToken);

        public ValueTask<IJournalMetadata?> UpdateMetadataAsync(IReadOnlyDictionary<string, string>? metadata, IEnumerable<string>? removedKeys, string? etag, CancellationToken cancellationToken) =>
            journal.UpdateMetadataAsync(metadata, removedKeys, etag, cancellationToken);
    }
}
