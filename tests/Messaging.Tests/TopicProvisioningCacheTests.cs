namespace Messaging.Tests;

public sealed class TopicProvisioningCacheTests
{
    private static readonly Topic TradeExecuted = new("quoting.trade-executed", DeliveryGuarantee.Durable);

    [Fact]
    public async Task A_provisioned_topic_is_never_provisioned_again()
    {
        var cache = new TopicProvisioningCache();
        var provisionings = 0;

        await cache.EnsureProvisionedOnceAsync(TradeExecuted, _ => Task.FromResult(++provisionings));
        await cache.EnsureProvisionedOnceAsync(TradeExecuted, _ => Task.FromResult(++provisionings));

        provisionings.ShouldBe(1);
    }

    [Fact]
    public async Task Publishers_arriving_while_a_topic_is_provisioned_wait_for_that_one_provisioning()
    {
        var cache = new TopicProvisioningCache();
        var brokerAnswer = new TaskCompletionSource();
        var provisionings = 0;
        Task Provision(Topic _)
        {
            provisionings++;
            return brokerAnswer.Task;
        }

        var first = cache.EnsureProvisionedOnceAsync(TradeExecuted, Provision);
        var second = cache.EnsureProvisionedOnceAsync(TradeExecuted, Provision);
        second.IsCompleted.ShouldBeFalse();
        brokerAnswer.SetResult();

        await Task.WhenAll(first, second);
        provisionings.ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_provisioning_reaches_every_waiting_publisher_and_is_attempted_again_by_the_next()
    {
        var cache = new TopicProvisioningCache();
        var brokerAnswer = new TaskCompletionSource();
        var first = cache.EnsureProvisionedOnceAsync(TradeExecuted, _ => brokerAnswer.Task);
        var waiting = cache.EnsureProvisionedOnceAsync(TradeExecuted, _ => Task.CompletedTask);
        brokerAnswer.SetException(new InvalidOperationException("Broker unreachable."));

        (await Should.ThrowAsync<InvalidOperationException>(first)).Message.ShouldBe("Broker unreachable.");
        (await Should.ThrowAsync<InvalidOperationException>(waiting)).Message.ShouldBe("Broker unreachable.");
        var retried = false;
        await cache.EnsureProvisionedOnceAsync(TradeExecuted, _ => Task.FromResult(retried = true));
        retried.ShouldBeTrue();
    }

    [Fact]
    public async Task Each_topic_is_provisioned_on_its_own()
    {
        var cache = new TopicProvisioningCache();
        var provisioned = new List<string>();

        Task Provision(Topic topic)
        {
            provisioned.Add(topic.Name);
            return Task.CompletedTask;
        }

        await cache.EnsureProvisionedOnceAsync(TradeExecuted, Provision);
        await cache.EnsureProvisionedOnceAsync(new Topic("instruments.option-chain-listed", DeliveryGuarantee.Durable), Provision);

        provisioned.ShouldBe(["quoting.trade-executed", "instruments.option-chain-listed"]);
    }
}
