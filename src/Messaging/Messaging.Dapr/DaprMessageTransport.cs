using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Dapr.Client;
using Dapr.Messaging.PublishSubscribe;
using Microsoft.Extensions.Options;

namespace Messaging.Dapr;

public sealed class DaprMessageTransport(
    DaprClient daprClient,
    DaprPublishSubscribeClient subscribeClient,
    IOptions<DaprTransportOptions> options) : IMessageTransport
{
    private const string EnvelopeContentType = "application/json";

    private readonly DaprTransportOptions transportOptions = options.Value;

    public ValueTask EnsureTopicExistsAsync(Topic topic, CancellationToken cancellationToken) => ValueTask.CompletedTask;

    public async ValueTask SendAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        var envelope = new DaprMessageEnvelope(message.Key, message.MessageId, new Dictionary<string, string>(message.Headers), message.Payload.ToArray());
        await daprClient.PublishByteEventAsync(
            transportOptions.CompetingPubSubName,
            message.Topic.Name,
            JsonSerializer.SerializeToUtf8Bytes(envelope, DaprEnvelopeJsonContext.Default.DaprMessageEnvelope),
            EnvelopeContentType,
            new Dictionary<string, string> { ["partitionKey"] = message.Key },
            cancellationToken);
    }

    public async IAsyncEnumerable<IncomingMessage> ReceiveAsync(Subscription subscription, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pendingMessages = Channel.CreateBounded<PendingDaprMessage>(new BoundedChannelOptions(1) { SingleReader = true });
        var pubSubName = subscription.Mode == ConsumptionMode.Competing ? transportOptions.CompetingPubSubName : transportOptions.BroadcastPubSubName;
        var subscriptionOptions = new DaprSubscriptionOptions(new MessageHandlingPolicy(transportOptions.MessageHandlingTimeout, TopicResponseAction.Retry));

        await using var daprSubscription = await subscribeClient.SubscribeAsync(
            pubSubName,
            subscription.Topic.Name,
            subscriptionOptions,
            async (message, handlingCancellation) =>
            {
                var pending = new PendingDaprMessage(ReadEnvelope(message.Data));
                await pendingMessages.Writer.WriteAsync(pending, handlingCancellation);
                return await pending.Decision.Task.WaitAsync(handlingCancellation);
            },
            cancellationToken);

        await foreach (var pending in pendingMessages.Reader.ReadAllAsync(cancellationToken))
        {
            yield return new IncomingMessage(
                pending.Envelope.Key,
                pending.Envelope.Payload,
                pending.Envelope.Headers,
                _ => pending.Decide(TopicResponseAction.Success),
                _ => pending.Decide(TopicResponseAction.Retry));
        }
    }

    private static DaprMessageEnvelope ReadEnvelope(ReadOnlyMemory<byte> data) =>
        JsonSerializer.Deserialize(data.Span, DaprEnvelopeJsonContext.Default.DaprMessageEnvelope)
        ?? throw new InvalidOperationException("Dapr message does not carry a messaging envelope.");

    private sealed class PendingDaprMessage(DaprMessageEnvelope envelope)
    {
        public DaprMessageEnvelope Envelope { get; } = envelope;

        public TaskCompletionSource<TopicResponseAction> Decision { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask Decide(TopicResponseAction action)
        {
            Decision.TrySetResult(action);
            return ValueTask.CompletedTask;
        }
    }
}
