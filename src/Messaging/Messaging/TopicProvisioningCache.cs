using System.Collections.Concurrent;

namespace Messaging;

public sealed class TopicProvisioningCache
{
    private readonly ConcurrentDictionary<string, Task> provisionedTopics = new();

    public async Task EnsureProvisionedOnceAsync(Topic topic, Func<Topic, Task> provisionTopic)
    {
        var claim = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provisioning = provisionedTopics.GetOrAdd(topic.Name, claim.Task);
        if (provisioning == claim.Task)
        {
            await ProvisionAsync(topic, provisionTopic, claim);
            return;
        }

        await provisioning;
    }

    private async Task ProvisionAsync(Topic topic, Func<Topic, Task> provisionTopic, TaskCompletionSource claim)
    {
        try
        {
            await provisionTopic(topic);
            claim.SetResult();
        }
        catch (Exception failure)
        {
            provisionedTopics.TryRemove(KeyValuePair.Create(topic.Name, claim.Task));
            claim.SetException(failure);
            throw;
        }
    }
}
