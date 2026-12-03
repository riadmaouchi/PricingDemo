using System.Data.Common;
using Confluent.Kafka;
using Messaging.KafkaProtocol;

namespace Messaging.EventHubs;

public static class EventHubsNamespace
{
    private const int KafkaPort = 9093;
    private const int EmulatorKafkaPort = 9092;
    private const string ConnectionStringUsername = "$ConnectionString";

    public static void ConnectThroughKafka(KafkaProtocolOptions options, string connectionString, string? kafkaEndpoint = null)
    {
        var parts = new DbConnectionStringBuilder { ConnectionString = connectionString };
        if (!parts.TryGetValue("Endpoint", out var endpoint) || !Uri.TryCreate(endpoint.ToString(), UriKind.Absolute, out var namespaceAddress))
        {
            throw new InvalidOperationException("An Event Hubs connection string names its namespace with Endpoint=sb://<namespace>.");
        }

        var isEmulator = parts.TryGetValue("UseDevelopmentEmulator", out var emulator) && bool.TryParse(emulator.ToString(), out var isDevelopment) && isDevelopment;
        options.BootstrapServers = kafkaEndpoint ?? $"{namespaceAddress.Host}:{(isEmulator ? EmulatorKafkaPort : KafkaPort)}";
        options.SecurityProtocol = isEmulator ? SecurityProtocol.SaslPlaintext : SecurityProtocol.SaslSsl;
        options.SaslUsername = ConnectionStringUsername;
        options.SaslPassword = isEmulator ? WithEndpoint(connectionString, $"sb://{options.BootstrapServers}") : connectionString;
        options.ProvisionsTopics = false;
    }

    private static readonly string[] EmulatorKeys = ["SharedAccessKeyName=", "SharedAccessKey=", "UseDevelopmentEmulator="];

    private static string WithEndpoint(string connectionString, string endpoint) =>
        string.Join(';', connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => EmulatorKeys.Any(key => part.StartsWith(key, StringComparison.OrdinalIgnoreCase)))
            .Prepend($"Endpoint={endpoint}"));
}
