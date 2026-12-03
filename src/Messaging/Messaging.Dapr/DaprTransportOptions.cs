namespace Messaging.Dapr;

public sealed class DaprTransportOptions
{
    public string CompetingPubSubName { get; set; } = "messaging";

    public string BroadcastPubSubName { get; set; } = "messaging-broadcast";

    public TimeSpan MessageHandlingTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
