using System.Collections.Concurrent;

namespace Messaging;

public sealed class TopicProvisioningCache
{
    private readonly ConcurrentDictionary<string, Lazy<Task>> provisionedTopics = new();

    public async Task EnsureProvisionedOnceAsync(Topic topic, Func<Topic, Task> provisionTopic)
    {
        var provisioning = provisionedTopics.GetOrAdd(topic.Name, _ => new Lazy<Task>(() => provisionTopic(topic)));
        try
        {
            await provisioning.Value;
        }
        catch
        {
            provisionedTopics.TryRemove(KeyValuePair.Create(topic.Name, provisioning));
            throw;
        }
    }
}
