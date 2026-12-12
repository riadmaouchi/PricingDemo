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
    private readonly Dictionary<string, int> failedAttempts = [];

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
        var identity = DeadLetters.IdentityOf(incoming);
        TMessage message;
        try
        {
            message = serializers.For(subscription.Topic).Deserialize<TMessage>(incoming.Payload);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogMessageUnreadable(exception, subscription.Topic.Name, incoming.Key);
            await DeadLetterOrRedeliverAsync(incoming, identity, $"unreadable: {exception.Message}", 1, stoppingToken);
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler<TMessage>>();
            await handler.HandleAsync(message, stoppingToken);
            await incoming.AcknowledgeAsync(stoppingToken);
            failedAttempts.Remove(identity);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogMessageHandlingFailed(exception, subscription.Topic.Name, incoming.Key);
            var attempts = failedAttempts.GetValueOrDefault(identity) + 1;
            failedAttempts[identity] = attempts;
            if (attempts >= MessageConsumption.MaximumHandlingAttempts)
            {
                await DeadLetterOrRedeliverAsync(incoming, identity, $"failed {attempts} times: {exception.Message}", attempts, stoppingToken);
                return;
            }

            if (failedAttempts.Count > MessageConsumption.MostTrackedFailures)
            {
                failedAttempts.Clear();
            }

            DeadLetters.CountRedelivered(subscription);
            await Task.Delay(MessageConsumption.RedeliveryDelayAfter(attempts), timeProvider, stoppingToken);
            await incoming.RejectForRedeliveryAsync(stoppingToken);
        }
    }

    private async Task DeadLetterOrRedeliverAsync(IncomingMessage incoming, string identity, string reason, int attempts, CancellationToken stoppingToken)
    {
        try
        {
            await transport.SendAsync(DeadLetters.Of(incoming, subscription, reason, attempts), stoppingToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogDeadLetteringFailed(exception, subscription.Topic.Name, incoming.Key);
            await Task.Delay(MessageConsumption.LongestRedeliveryDelay, timeProvider, stoppingToken);
            await incoming.RejectForRedeliveryAsync(stoppingToken);
            return;
        }

        await incoming.AcknowledgeAsync(stoppingToken);
        failedAttempts.Remove(identity);
        DeadLetters.CountDeadLettered(subscription);
        LogDeadLettered(subscription.Topic.Name, incoming.Key, attempts, reason);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Subscription to {Topic} interrupted, resubscribing")]
    private partial void LogSubscriptionInterrupted(Exception exception, string topic);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling message {Key} from {Topic} failed")]
    private partial void LogMessageHandlingFailed(Exception exception, string topic, string key);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {Key} from {Topic} cannot be read")]
    private partial void LogMessageUnreadable(Exception exception, string topic, string key);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Message {Key} from {Topic} moved to the dead-letter topic after {Attempts} attempts: {Reason}")]
    private partial void LogDeadLettered(string topic, string key, int attempts, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {Key} from {Topic} could not reach the dead-letter topic, redelivering it")]
    private partial void LogDeadLetteringFailed(Exception exception, string topic, string key);
}

public static class MessageConsumption
{
    public const int MaximumHandlingAttempts = 20;

    public const int MostTrackedFailures = 10_000;

    public static readonly TimeSpan DelayBeforeResubscribing = TimeSpan.FromSeconds(2);

    public static readonly TimeSpan FirstRedeliveryDelay = TimeSpan.FromSeconds(1);

    public static readonly TimeSpan LongestRedeliveryDelay = TimeSpan.FromMinutes(1);

    public static TimeSpan RedeliveryDelayAfter(int failedAttempts) =>
        TimeSpan.FromTicks(Math.Min(LongestRedeliveryDelay.Ticks, FirstRedeliveryDelay.Ticks << Math.Min(failedAttempts - 1, 20)));
}
