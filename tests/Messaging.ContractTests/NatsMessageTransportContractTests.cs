using Messaging.Nats;
using Microsoft.Extensions.Options;
using NATS.Client.Core;
using Testcontainers.Nats;

namespace Messaging.ContractTests;

public sealed class NatsJetStreamFixture : IAsyncLifetime
{
    private readonly NatsContainer container = new NatsBuilder("nats:2.15.3").WithCommand("--jetstream").Build();

    public NatsConnection? Connection { get; private set; }

    public async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        Connection = new NatsConnection(new NatsOpts { Url = container.GetConnectionString() });
        await Connection.ConnectAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Connection is not null)
        {
            await Connection.DisposeAsync();
        }

        await container.DisposeAsync();
    }
}

public sealed class NatsMessageTransportContractTests(NatsJetStreamFixture fixture) : MessageTransportContract, IClassFixture<NatsJetStreamFixture>
{
    protected override IMessageTransport CreateTransport(string instanceId) =>
        new NatsMessageTransport(fixture.Connection!, Options.Create(new NatsTransportOptions { RedeliveryDelay = TimeSpan.FromMilliseconds(100) }));
}
