using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Messaging;

public sealed partial class MessageConsumerService<TMessage>(
    Subscription subscription,
    IMessageTransport transport,
    MessageSerializers serializers,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<MessageConsumerService<TMessage>> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await transport.EnsureTopicExistsAsync(subscription.Topic, stoppingToken);
                await ConsumeUntilStoppedAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogSubscriptionInterrupted(exception, subscription.Topic.Name);
                await Task.Delay(MessageConsumption.DelayBeforeResubscribing, timeProvider, stoppingToken);
            }
        }
    }

    private async Task ConsumeUntilStoppedAsync(CancellationToken stoppingToken)
    {
        await foreach (var incoming in transport.ReceiveAsync(subscription, stoppingToken))
        {
            await HandleIncomingMessageAsync(incoming, stoppingToken);
        }
    }

    private async Task HandleIncomingMessageAsync(IncomingMessage incoming, CancellationToken stoppingToken)
    {
        using var activity = TraceContextPropagation.StartConsumerActivity(subscription.Topic, incoming.Headers);
        try
        {
            var message = serializers.For(subscription.Topic).Deserialize<TMessage>(incoming.Payload);
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler<TMessage>>();
            await handler.HandleAsync(message, stoppingToken);
            await incoming.AcknowledgeAsync(stoppingToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogMessageHandlingFailed(exception, subscription.Topic.Name, incoming.Key);
            await incoming.RejectForRedeliveryAsync(stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Subscription to {Topic} interrupted, resubscribing")]
    private partial void LogSubscriptionInterrupted(Exception exception, string topic);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling message {Key} from {Topic} failed")]
    private partial void LogMessageHandlingFailed(Exception exception, string topic, string key);
}

public static class MessageConsumption
{
    public static readonly TimeSpan DelayBeforeResubscribing = TimeSpan.FromSeconds(2);
}
