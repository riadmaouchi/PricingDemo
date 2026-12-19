namespace Messaging.Tests;

public sealed class LatestValuePerKeyTests
{
    [Fact]
    public async Task A_key_busy_delivering_keeps_only_its_latest_value_while_another_key_is_delivered_at_once()
    {
        var slowReleased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slowStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var delivered = new List<(string Key, int Value)>();
        var perKey = new LatestValuePerKey<string, int>(
            async (key, value) =>
            {
                lock (delivered)
                {
                    delivered.Add((key, value));
                }

                if (key == "slow" && value == 1)
                {
                    slowStarted.TrySetResult();
                    await slowReleased.Task;
                }
            },
            (_, _) => { });

        var firstSlow = perKey.Offer("slow", 1);
        await slowStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await perKey.Offer("slow", 2);
        await perKey.Offer("slow", 3);
        await perKey.Offer("fast", 7);
        perKey.PendingKeys.ShouldBe(1);
        slowReleased.SetResult();
        await firstSlow;

        delivered.ShouldBe([("slow", 1), ("fast", 7), ("slow", 3)]);
        perKey.PendingKeys.ShouldBe(0);
    }

    [Fact]
    public async Task A_failed_delivery_is_reported_with_its_key_and_the_next_value_still_goes()
    {
        var failures = new List<string>();
        var delivered = new List<int>();
        var perKey = new LatestValuePerKey<string, int>(
            (_, value) =>
            {
                if (value == 1)
                {
                    throw new InvalidOperationException("grain away");
                }

                delivered.Add(value);
                return Task.CompletedTask;
            },
            (key, exception) => failures.Add($"{key}: {exception.Message}"));

        await perKey.Offer("BTC", 1);
        await perKey.Offer("BTC", 2);

        (failures.Single(), delivered.Single()).ShouldBe(("BTC: grain away", 2));
    }
}
