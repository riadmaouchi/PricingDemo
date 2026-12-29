namespace Messaging;

public sealed class SharedConnection<TConnection>(Func<Task<TConnection>> connect, Func<TConnection, bool> isOpen)
    where TConnection : class
{
    private readonly object gate = new();
    private Task<TConnection>? current;

    public Task<TConnection> OpenAsync()
    {
        var claim = new TaskCompletionSource<TConnection>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (current is { } shared && IsUsable(shared))
            {
                return shared;
            }

            current = claim.Task;
        }

        return ConnectAsync(claim);
    }

    public Task<TConnection>? Current
    {
        get
        {
            lock (gate)
            {
                return current;
            }
        }
    }

    private bool IsUsable(Task<TConnection> shared) =>
        !shared.IsCompleted || (shared.IsCompletedSuccessfully && isOpen(shared.Result));

    private async Task<TConnection> ConnectAsync(TaskCompletionSource<TConnection> claim)
    {
        try
        {
            claim.SetResult(await connect());
        }
        catch (Exception exception)
        {
            claim.SetException(exception);
        }

        return await claim.Task;
    }
}
