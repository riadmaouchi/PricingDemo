using System.Collections.Concurrent;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

public sealed class GrainCallsHeldForTests : IIncomingGrainCallFilter
{
    private static readonly ConcurrentDictionary<(string Call, Guid RequestId), HeldCall> Held = [];

    public static HeldCall HoldTheNextRecordOf(Guid requestId) => Held[(nameof(IQuoteBlotterGrain.RecordAsync), requestId)] = new HeldCall();

    public static HeldCall HoldTheNextPullOf(Guid requestId) => Held[(nameof(IQuoteStreamGrain.PullAsync), requestId)] = new HeldCall();

    public async Task Invoke(IIncomingGrainCallContext context)
    {
        if (RequestOf(context) is { } requestId && Held.TryRemove((context.InterfaceMethod.Name, requestId), out var held))
        {
            await held.UntilReleasedAsync();
        }

        await context.Invoke();
    }

    private static Guid? RequestOf(IIncomingGrainCallContext context) => context.InterfaceMethod.Name switch
    {
        nameof(IQuoteBlotterGrain.RecordAsync) when context.Request.GetArgument(0) is QuoteStreamView view => view.RequestId,
        nameof(IQuoteStreamGrain.PullAsync) when context.TargetId.TryGetGuidKey(out var requestId, out _) => requestId,
        _ => null,
    };

    public sealed class HeldCall
    {
        private readonly TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Arrived => arrived.Task;

        public void Release() => released.TrySetResult();

        public void Lose() => released.TrySetException(new TimeoutException("The silo of the request stopped."));

        internal Task UntilReleasedAsync()
        {
            arrived.TrySetResult();
            return released.Task;
        }
    }
}
