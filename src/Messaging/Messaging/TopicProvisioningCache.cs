using System.Collections.Concurrent;

namespace Messaging;

public sealed class TopicProvisioningCache
{
    private readonly ConcurrentDictionary<string, Lazy<Task>> provisionedTopics = new();

    public Task EnsureProvisionedOnceAsync(Topic topic, Func<Topic, Task> provisionTopic) =>
        provisionedTopics.GetOrAdd(topic.Name, _ => new Lazy<Task>(() => provisionTopic(topic))).Value;
}
