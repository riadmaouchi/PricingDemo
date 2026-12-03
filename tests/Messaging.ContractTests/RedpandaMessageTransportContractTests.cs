using Messaging.KafkaProtocol;
using Microsoft.Extensions.Options;
using Testcontainers.Redpanda;

namespace Messaging.ContractTests;

public sealed class RedpandaFixture : IAsyncLifetime
{
    private readonly RedpandaContainer container = new RedpandaBuilder("redpandadata/redpanda:v26.3.1").Build();

    public string BootstrapServers => container.GetBootstrapAddress();

    public async ValueTask InitializeAsync() => await container.StartAsync();

    public async ValueTask DisposeAsync() => await container.DisposeAsync();
}

public sealed class RedpandaMessageTransportContractTests(RedpandaFixture fixture) : MessageTransportContract, IClassFixture<RedpandaFixture>
{
    protected override IMessageTransport CreateTransport(string instanceId) =>
        new KafkaProtocolMessageTransport(Options.Create(new KafkaProtocolOptions
        {
            BootstrapServers = fixture.BootstrapServers,
            InstanceId = instanceId,
            PartitionCount = 3,
            RedeliveryDelay = TimeSpan.FromMilliseconds(100),
        }), TimeProvider.System);
}
