namespace Pricing.Grains.Tests;

public sealed class HeldStore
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
