using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using MarketData.Adapters.FeedSharing;
using MarketData.Tests.FeedSharing;
using MarketData.UseCases.FeedSharing;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace MarketData.ContractTests;

public sealed class InMemoryInstrumentFeedClaimsContractTests : InstrumentFeedClaimsContract
{
    protected override IInstrumentFeedClaims Claims { get; } = new InMemoryInstrumentFeedClaims(TimeProvider.System);
}

public sealed class ValkeyInstrumentFeedClaimsContractTests : InstrumentFeedClaimsContract, IAsyncLifetime
{
    private readonly RedisContainer store = new RedisBuilder("valkey/valkey:8.1")
        .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing()))
        .Build();

    private ConnectionMultiplexer? valkey;

    protected override IInstrumentFeedClaims Claims => new ValkeyInstrumentFeedClaims(valkey!);

    public async ValueTask InitializeAsync()
    {
        await store.StartAsync(TestContext.Current.CancellationToken);
        valkey = await ConnectionMultiplexer.ConnectAsync(store.GetConnectionString());
    }

    public async ValueTask DisposeAsync()
    {
        if (valkey is not null)
        {
            await valkey.DisposeAsync();
        }

        await store.DisposeAsync();
    }
}
