using Confluent.Kafka;

namespace Messaging.KafkaProtocol;

public sealed class KafkaProtocolOptions
{
    public string BootstrapServers { get; set; } = "localhost:9092";

    public SecurityProtocol SecurityProtocol { get; set; } = SecurityProtocol.Plaintext;

    public string? SaslUsername { get; set; }

    public string? SaslPassword { get; set; }

    public bool ProvisionsTopics { get; set; } = true;

    public int PartitionCount { get; set; } = 6;

    public short ReplicationFactor { get; set; } = 1;

    public string InstanceId { get; set; } = Environment.MachineName;

    public TimeSpan DurableRetention { get; set; } = TimeSpan.FromDays(7);

    public TimeSpan RedeliveryDelay { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan AcknowledgementCommitInterval { get; set; } = TimeSpan.FromSeconds(1);

    public void Authenticate(ClientConfig client)
    {
        client.BootstrapServers = BootstrapServers;
        client.SecurityProtocol = SecurityProtocol;
        if (SaslUsername is not null)
        {
            client.SaslMechanism = SaslMechanism.Plain;
            client.SaslUsername = SaslUsername;
            client.SaslPassword = SaslPassword;
        }
    }
}
