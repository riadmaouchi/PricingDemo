namespace Messaging;

public sealed class LatestValuePerKey<TKey, TValue>(Func<TKey, TValue, Task> deliver, Action<TKey, Exception> onDeliveryFailed)
    where TKey : notnull
{
    private readonly object gate = new();
    private readonly Dictionary<TKey, TValue> pending = [];
    private readonly HashSet<TKey> draining = [];

    public Task Offer(TKey key, TValue value)
    {
        lock (gate)
        {
            pending[key] = value;
            if (!draining.Add(key))
            {
                return Task.CompletedTask;
            }
        }

        return Task.Run(() => DrainAsync(key));
    }

    public int PendingKeys
    {
        get
        {
            lock (gate)
            {
                return pending.Count;
            }
        }
    }

    private async Task DrainAsync(TKey key)
    {
        while (true)
        {
            TValue value;
            lock (gate)
            {
                if (!pending.Remove(key, out var latest))
                {
                    draining.Remove(key);
                    return;
                }

                value = latest;
            }

            try
            {
                await deliver(key, value);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                onDeliveryFailed(key, exception);
            }
        }
    }
}
