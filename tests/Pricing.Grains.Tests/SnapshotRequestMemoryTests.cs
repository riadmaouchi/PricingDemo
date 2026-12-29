using System.Text.Json;
using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class SnapshotRequestMemoryTests
{
    private readonly StoreForTests store = new();
    private readonly SnapshotRequestMemory memory;

    public SnapshotRequestMemoryTests() => memory = new SnapshotRequestMemory(store, new NoGrainForTests());

    [Fact]
    public void Nothing_is_recalled_of_a_request_never_kept() => memory.Recall().ShouldBeNull();

    [Fact]
    public async Task A_request_is_recalled_with_its_decisions_its_waiting_legs_and_its_mark_outs()
    {
        var kept = RequestWith(unpublishedLegs: 2) with
        {
            SettledAt = TestClock.Current.GetUtcNow(),
            HistoryArchived = true,
            MarkOuts = [new MarkOutPoint(1_000, 101m, 1m, TestClock.Current.GetUtcNow())],
        };

        await memory.KeepAsync(kept);
        var recalled = memory.Recall().ShouldNotBeNull();

        recalled.Request.RequestId.ShouldBe(kept.Request.RequestId);
        recalled.Request.Decisions.ShouldBe(kept.Request.Decisions);
        recalled.UnpublishedLegs.ShouldBe(kept.UnpublishedLegs);
        recalled.MarkOuts.ShouldBe(kept.MarkOuts);
        (recalled.SettledAt, recalled.HistoryArchived).ShouldBe((kept.SettledAt, true));
    }

    [Fact]
    public async Task A_change_made_while_another_is_written_is_written_after_it_and_never_with_it()
    {
        var firstWrite = store.HoldTheNextWrite();

        var first = memory.KeepAsync(RequestWith(unpublishedLegs: 1));
        var second = memory.KeepAsync(RequestWith(unpublishedLegs: 2));

        memory.Recall()!.UnpublishedLegs.Count.ShouldBe(1);
        firstWrite.SetResult();
        await Task.WhenAll([first, second]);
        store.Written.Select(request => JsonSerializer.Deserialize<KeptRequest>(request, QuoteStreamJournal.Wire)!.UnpublishedLegs.Count).ShouldBe([1, 2]);
    }

    [Fact]
    public async Task Nothing_is_written_after_a_write_that_failed()
    {
        store.HoldTheNextWrite().SetException(new IOException("The store is unreachable."));

        var refusedTrade = memory.KeepAsync(RequestWith(unpublishedLegs: 1));
        var later = memory.KeepAsync(RequestWith(unpublishedLegs: 2));

        await Should.ThrowAsync<IOException>(refusedTrade);
        await Should.ThrowAsync<IOException>(later);
        store.Written.ShouldBeEmpty();
    }

    private static KeptRequest RequestWith(int unpublishedLegs)
    {
        var option = new QuotedOption(Guid.NewGuid(), "BTC", DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30)), 60_000m, QuotedRight.Call);
        var request = new QuoteStream(Guid.NewGuid(), "client-1", option, 2m, TestClock.Current.GetUtcNow(), TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        return new KeptRequest(request.Snapshot(), [.. Enumerable.Range(0, unpublishedLegs).Select(_ => Guid.NewGuid())], null, false, []);
    }

    private sealed class NoGrainForTests : IGrainContextAccessor
    {
        public IGrainContext GrainContext => null!;
    }

    private sealed class StoreForTests : IPersistentStateFactory, IPersistentState<RequestSnapshotRecord>
    {
        private Task nextWrite = Task.CompletedTask;

        public List<string> Written { get; } = [];

        public RequestSnapshotRecord State { get; set; } = new();

        public string? Etag => null;

        public bool RecordExists => Written.Count > 0;

        public TaskCompletionSource HoldTheNextWrite()
        {
            var held = new TaskCompletionSource();
            nextWrite = held.Task;
            return held;
        }

        public IPersistentState<TState> Create<TState>(IGrainContext context, IPersistentStateConfiguration config)
        {
            (config.StorageName, config.StateName).ShouldBe((QuotingStorage.Name, SnapshotRequestMemory.SnapshotName));
            return (IPersistentState<TState>)(object)this;
        }

        public async Task WriteStateAsync()
        {
            var write = nextWrite;
            nextWrite = Task.CompletedTask;
            await write;
            Written.Add(State.Request!);
        }

        public Task ReadStateAsync() => Task.CompletedTask;

        public Task ClearStateAsync() => Task.CompletedTask;
    }
}
