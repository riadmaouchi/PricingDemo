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

    public static async Task PublishersRacingAfterAFailedProvisioningProvisionItAgainUntilItSucceeds()
    {
        var cache = new TopicProvisioningCache();
        var topic = new Topic("quoting.trade-executed", DeliveryGuarantee.Durable);
        var attempts = 0;
        var failures = 0;

        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            try
            {
                await cache.EnsureProvisionedOnceAsync(topic, async _ =>
                {
                    var attempt = Interlocked.Increment(ref attempts);
                    await Task.Yield();
                    if (attempt == 1)
                    {
                        throw new InvalidOperationException("Broker unreachable.");
                    }
                });
            }
            catch (InvalidOperationException)
            {
                Interlocked.Increment(ref failures);
            }
        })));

        await cache.EnsureProvisionedOnceAsync(topic, async _ =>
        {
            Interlocked.Increment(ref attempts);
            await Task.Yield();
        });

        Specification.Assert(attempts is 1 or 2 && failures >= 1, $"{attempts} provisioning attempts and {failures} failures seen.");
        await cache.EnsureProvisionedOnceAsync(topic, _ => throw new InvalidOperationException("A provisioned topic is provisioned again."));
    }
}
