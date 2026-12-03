using Messaging;
using Microsoft.Coyote.Specifications;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(TopicProvisioningCache))]
public static class TopicProvisioningConcurrencyScenarios
{
    public static async Task PublishersRacingToEnsureATopicProvisionItExactlyOnce()
    {
        var cache = new TopicProvisioningCache();
        var topic = new Topic("instruments.option-chain-listed", DeliveryGuarantee.Durable);
        var provisioningCount = 0;

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => cache.EnsureProvisionedOnceAsync(topic, async _ =>
        {
            Interlocked.Increment(ref provisioningCount);
            await Task.Yield();
        }))));

        Specification.Assert(provisioningCount == 1, $"Topic was provisioned {provisioningCount} times.");
    }
}
