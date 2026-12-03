namespace Messaging;

public sealed record Subscription(Topic Topic, string ConsumerGroup, ConsumptionMode Mode);
