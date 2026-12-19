using Messaging;
using Microsoft.Coyote.Specifications;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(LatestValuePerKey<,>))]
public static class LatestValuePerKeyConcurrencyScenarios
{
    public static async Task EachKeyReceivesItsLatestValueOneAtATimeWhileASlowKeyNeverDelaysAnother()
    {
        var slowDeliveryReleased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fastKeyDelivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new object();
        var delivering = new Dictionary<string, int>();
        var latestDelivered = new Dictionary<string, int>();
        async Task Deliver(string key, int value)
        {
            lock (gate)
            {
                delivering[key] = delivering.GetValueOrDefault(key) + 1;
                Specification.Assert(delivering[key] == 1, $"Two deliveries of {key} ran at once.");
            }

            if (key == "slow")
            {
                await slowDeliveryReleased.Task;
            }

            lock (gate)
            {
                Specification.Assert(value >= latestDelivered.GetValueOrDefault(key), $"{key} received {value} after a newer value.");
                latestDelivered[key] = value;
                delivering[key]--;
            }

            if (key == "fast" && value == 2)
            {
                fastKeyDelivered.TrySetResult();
            }
        }

        var perKey = new LatestValuePerKey<string, int>(Deliver, (_, _) => { });
        var drains = new List<Task>();
        var slowOffers = Task.Run(() =>
        {
            for (var value = 1; value <= 3; value++)
            {
                lock (drains)
                {
                    drains.Add(perKey.Offer("slow", value));
                }
            }
        });
        var fastOffers = Task.Run(() =>
        {
            for (var value = 1; value <= 2; value++)
            {
                lock (drains)
                {
                    drains.Add(perKey.Offer("fast", value));
                }
            }
        });
        await Task.WhenAll(new[] { slowOffers, fastOffers }.AsEnumerable());

        await fastKeyDelivered.Task;
        slowDeliveryReleased.TrySetResult();
        Task[] started;
        lock (drains)
        {
            started = [.. drains];
        }

        await Task.WhenAll(started.AsEnumerable());

        Specification.Assert(latestDelivered["slow"] == 3, $"The slow key ended on {latestDelivered.GetValueOrDefault("slow")}, not on its latest value.");
        Specification.Assert(latestDelivered["fast"] == 2, "The fast key never received its latest value while the slow one was stalled.");
        Specification.Assert(perKey.PendingKeys == 0, "A value was left waiting once every drain ended.");
    }

    public static async Task AFailedDeliveryIsReportedAndTheNextValueOfTheKeyStillArrives()
    {
        int[] failures = [0];
        var delivered = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var perKey = new LatestValuePerKey<string, int>(
            (_, value) => value == 1 ? Task.FromException(new InvalidOperationException("grain away")) : CompleteWith(delivered, value),
            (_, _) => Interlocked.Increment(ref failures[0]));

        await perKey.Offer("key", 1);
        await perKey.Offer("key", 2);

        Specification.Assert(await delivered.Task == 2, "The value after a failed delivery was not delivered.");
        Specification.Assert(Volatile.Read(ref failures[0]) == 1, "The failed delivery was not reported once.");
    }

    private static Task CompleteWith(TaskCompletionSource<int> delivered, int value)
    {
        delivered.TrySetResult(value);
        return Task.CompletedTask;
    }
}
