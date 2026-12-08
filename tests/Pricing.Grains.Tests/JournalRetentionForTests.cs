using System.Collections.Concurrent;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class JournalRetentionForTests : IQuoteRequestJournalRetention
{
    public static readonly JournalRetentionForTests Shared = new();

    private readonly ConcurrentQueue<(GrainId Request, TimeSpan Retention)> retentions = new();

    public IReadOnlyList<TimeSpan> Of(GrainId request) => [.. retentions.Where(kept => kept.Request == request).Select(kept => kept.Retention)];

    public Task KeepForAsync(GrainId request, TimeSpan retention)
    {
        retentions.Enqueue((request, retention));
        return Task.CompletedTask;
    }
}
