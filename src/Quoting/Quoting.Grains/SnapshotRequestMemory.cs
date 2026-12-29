using System.Text.Json;

namespace Quoting.Grains;

[GenerateSerializer]
[Alias("Quoting.RequestSnapshotRecord")]
public sealed class RequestSnapshotRecord
{
    [Id(0)]
    public string? Request { get; set; }
}

public sealed class SnapshotRequestMemory(IPersistentStateFactory states, IGrainContextAccessor grain) : IRequestMemory
{
    public const string StateName = "request-snapshot";

    private readonly IPersistentState<RequestSnapshotRecord> snapshot = states.Create<RequestSnapshotRecord>(grain.GrainContext, new RequestSnapshotState());
    private Task lastWrite = Task.CompletedTask;

    public KeptRequest? Recall() =>
        snapshot.State.Request is { } request ? JsonSerializer.Deserialize<KeptRequest>(request, QuoteStreamJournal.Wire) : null;

    public Task KeepAsync(KeptRequest request) =>
        lastWrite = WriteAfterAsync(lastWrite, JsonSerializer.Serialize(request, QuoteStreamJournal.Wire));

    private async Task WriteAfterAsync(Task previousWrite, string request)
    {
        await previousWrite;
        snapshot.State.Request = request;
        await snapshot.WriteStateAsync();
    }

    private sealed class RequestSnapshotState : IPersistentStateConfiguration
    {
        public string StateName => SnapshotRequestMemory.StateName;

        public string StorageName => QuotingStorage.Name;
    }
}
