using System.Collections.Concurrent;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

public sealed class BlotterRecordsHeldForTests : IIncomingGrainCallFilter
{
    private static readonly ConcurrentDictionary<Guid, HeldRecord> Held = [];

    public static HeldRecord HoldTheNextOf(Guid requestId) => Held[requestId] = new HeldRecord();

    public async Task Invoke(IIncomingGrainCallContext context)
    {
        if (context.InterfaceMethod?.Name == nameof(IQuoteBlotterGrain.RecordAsync)
            && context.Request.GetArgument(0) is QuoteStreamView view
            && Held.TryRemove(view.RequestId, out var held))
        {
            await held.UntilReleasedAsync();
        }

        await context.Invoke();
    }

    public sealed class HeldRecord
    {
        private readonly TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Arrived => arrived.Task;

        public void Release() => released.TrySetResult();

        internal Task UntilReleasedAsync()
        {
            arrived.TrySetResult();
            return released.Task;
        }
    }
}
