using System.Buffers;
using System.Collections.Concurrent;
using Orleans.Journaling;

namespace Pricing.Grains.Tests;

public sealed class JournalOutagesForTests(IJournalStorageProvider journals) : IJournalStorageProvider
{
    private readonly ConcurrentDictionary<Guid, bool> unwritable = new();
    private readonly ConcurrentDictionary<Guid, HeldWrites> held = new();

    public void MakeUnwritableFor(Guid requestId) => unwritable[requestId] = true;

    public void MakeWritableFor(Guid requestId) => unwritable.TryRemove(requestId, out _);

    public HeldWrites HoldWritesOf(Guid requestId) => held[requestId] = new HeldWrites();

    private async ValueTask WriteAsync(string journal, Func<ValueTask> write)
    {
        if (held.FirstOrDefault(request => IsOf(journal, request.Key)).Value is { } writes)
        {
            await writes.PassAsync();
        }

        if (IsUnwritable(journal))
        {
            throw new IOException("The journal store is unreachable.");
        }

        await write();
    }

    public IJournalStorage CreateStorage(JournalId journalId) => new Journal(journals.CreateStorage(journalId), journalId.ToString(), this);

    private bool IsUnwritable(string journal) =>
        unwritable.Keys.Any(requestId => IsOf(journal, requestId));

    private static bool IsOf(string journal, Guid requestId) =>
        journal.Contains(requestId.ToString("N"), StringComparison.OrdinalIgnoreCase) || journal.Contains(requestId.ToString(), StringComparison.OrdinalIgnoreCase);

    public sealed class HeldWrites
    {
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => started.Task;

        public void Release() => released.TrySetResult();

        internal Task PassAsync()
        {
            started.TrySetResult();
            return released.Task;
        }
    }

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
