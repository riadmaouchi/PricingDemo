using System.Net;
using System.Text;
using ContainerReadiness;
using Dapr.Client;
using Dapr.Messaging.PublishSubscribe;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Messaging.Dapr;
using Microsoft.Extensions.Options;
using Testcontainers.Redis;

namespace Messaging.ContractTests;

public sealed class DaprSidecarsFixture : IAsyncLifetime
{
    private const string DaprImage = "daprio/daprd:1.19.1";
    private const int SidecarCount = 3;
    private const int DaprHttpPort = 3500;
    private const int DaprGrpcPort = 3501;
    private const int DaprInternalGrpcPort = 3502;

    private readonly INetwork network = new NetworkBuilder().Build();
    private readonly List<IContainer> sidecars = [];
    private RedisContainer? redis;

    public IReadOnlyList<(DaprClient Publisher, DaprPublishSubscribeClient Subscriber)> Clients { get; private set; } = [];

    public async ValueTask InitializeAsync()
    {
        await network.CreateAsync();
        redis = new RedisBuilder("redis:8.2").WithNetwork(network).WithNetworkAliases("redis").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();
        await redis.StartAsync();
        for (var index = 0; index < SidecarCount; index++)
        {
            sidecars.Add(BuildSidecar());
        }

        await Task.WhenAll(sidecars.Select(sidecar => sidecar.StartAsync()));
        Clients =
        [
            .. sidecars.Select(sidecar =>
            {
                var grpcEndpoint = $"http://{sidecar.Hostname}:{sidecar.GetMappedPublicPort(DaprGrpcPort)}";
                var httpEndpoint = $"http://{sidecar.Hostname}:{sidecar.GetMappedPublicPort(DaprHttpPort)}";
                return (
                    new DaprClientBuilder().UseGrpcEndpoint(grpcEndpoint).UseHttpEndpoint(httpEndpoint).Build(),
                    new DaprPublishSubscribeClientBuilder().UseGrpcEndpoint(grpcEndpoint).UseHttpEndpoint(httpEndpoint).Build());
            }),
        ];
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var (publisher, _) in Clients)
        {
            publisher.Dispose();
        }

        await Task.WhenAll(sidecars.Select(sidecar => sidecar.DisposeAsync().AsTask()));
        if (redis is not null)
        {
            await redis.DisposeAsync();
        }

        await network.DisposeAsync();
    }

    private IContainer BuildSidecar() =>
        new ContainerBuilder(DaprImage)
            .WithNetwork(network)
            .WithResourceMapping(Encoding.UTF8.GetBytes(PubSubComponent("messaging", "{appID}")), FilePath.Of("/components/messaging.yaml"), fileMode: UnixFileModes.UserRead | UnixFileModes.GroupRead | UnixFileModes.OtherRead)
            .WithResourceMapping(Encoding.UTF8.GetBytes(PubSubComponent("messaging-broadcast", "{uuid}")), FilePath.Of("/components/messaging-broadcast.yaml"), fileMode: UnixFileModes.UserRead | UnixFileModes.GroupRead | UnixFileModes.OtherRead)
            .WithCommand(
                "./daprd", "--app-id", "contract-tests", "--resources-path", "/components",
                "--dapr-grpc-port", DaprGrpcPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--dapr-internal-grpc-port", DaprInternalGrpcPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--dapr-http-port", DaprHttpPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--log-level", "warn", "--enable-metrics=false")
            .WithPortBinding(DaprGrpcPort, assignRandomHostPort: true)
            .WithPortBinding(DaprHttpPort, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request
                .ForPort(DaprHttpPort)
                .ForPath("/v1.0/healthz/outbound")
                .ForStatusCode(HttpStatusCode.NoContent)))
            .Build();

    private static string PubSubComponent(string name, string consumerId) => $"""
        apiVersion: dapr.io/v1alpha1
        kind: Component
        metadata:
          name: {name}
        spec:
          type: pubsub.redis
          version: v1
          metadata:
            - name: redisHost
              value: redis:6379
            - name: consumerID
              value: "{consumerId}"
            - name: redeliverInterval
              value: 500ms
            - name: processingTimeout
              value: 1s
        """;
}

public sealed class DaprMessageTransportContractTests(DaprSidecarsFixture fixture) : MessageTransportContract, IClassFixture<DaprSidecarsFixture>
{
    protected override string RedeliveryLimitation =>
        "Dapr 1.19 streaming subscription with pubsub.redis does not redeliver a RETRY response within 60 s; under investigation.";

    protected override IMessageTransport CreateTransport(string instanceId)
    {
        var sidecarIndex = instanceId switch
        {
            "member-2" or "subscriber-2" => 1,
            "publisher" => 2,
            _ => 0,
        };
        var (publisher, subscriber) = fixture.Clients[sidecarIndex];
        return new DaprMessageTransport(publisher, subscriber, Options.Create(new DaprTransportOptions { MessageHandlingTimeout = TimeSpan.FromSeconds(10) }));
    }
}
