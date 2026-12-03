using Confluent.Kafka;
using Messaging.EventHubs;
using Messaging.KafkaProtocol;

namespace Messaging.Tests;

public sealed class EventHubsNamespaceTests
{
    private const string AzureNamespace = "Endpoint=sb://pricing-desk.servicebus.windows.net/;SharedAccessKeyName=feeders;SharedAccessKey=key-for-tests";
    private const string Emulator = "Endpoint=http://127.0.0.1:41234/;DefaultEndpointsProtocol=http;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=key-for-tests;UseDevelopmentEmulator=true;";

    private static KafkaProtocolOptions Connected(string connectionString, string? kafkaEndpoint = null)
    {
        var options = new KafkaProtocolOptions();
        EventHubsNamespace.ConnectThroughKafka(options, connectionString, kafkaEndpoint);
        return options;
    }

    [Fact]
    public void An_azure_namespace_is_reached_on_its_kafka_port_over_tls_with_the_connection_string_as_password()
    {
        var options = Connected(AzureNamespace);

        options.BootstrapServers.ShouldBe("pricing-desk.servicebus.windows.net:9093");
        options.SecurityProtocol.ShouldBe(SecurityProtocol.SaslSsl);
        options.SaslUsername.ShouldBe("$ConnectionString");
        options.SaslPassword.ShouldBe(AzureNamespace);
        options.ProvisionsTopics.ShouldBeFalse();
    }

    [Fact]
    public void The_emulator_is_reached_in_plain_text_on_its_kafka_port_whatever_port_its_endpoint_names()
    {
        var options = Connected(Emulator);

        options.BootstrapServers.ShouldBe("127.0.0.1:9092");
        options.SecurityProtocol.ShouldBe(SecurityProtocol.SaslPlaintext);
        options.SaslPassword.ShouldBe("Endpoint=sb://127.0.0.1:9092;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=key-for-tests;UseDevelopmentEmulator=true");
    }

    [Fact]
    public void The_emulator_advertises_the_kafka_endpoint_named_in_the_password_so_a_published_port_is_written_there()
    {
        var options = Connected(Emulator, "localhost:52011");

        options.BootstrapServers.ShouldBe("localhost:52011");
        options.SaslPassword.ShouldBe("Endpoint=sb://localhost:52011;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=key-for-tests;UseDevelopmentEmulator=true");
    }

    [Fact]
    public void A_kafka_endpoint_given_for_an_azure_namespace_replaces_the_bootstrap_server_and_keeps_the_password()
    {
        var options = Connected(AzureNamespace, "private-link.pricing-desk:9093");

        options.BootstrapServers.ShouldBe("private-link.pricing-desk:9093");
        options.SaslPassword.ShouldBe(AzureNamespace);
    }

    [Theory]
    [InlineData("SharedAccessKeyName=feeders;SharedAccessKey=key-for-tests")]
    [InlineData("Endpoint=not an address;SharedAccessKey=key-for-tests")]
    public void A_connection_string_without_a_namespace_address_is_refused(string connectionString) =>
        Should.Throw<InvalidOperationException>(() => Connected(connectionString));
}
