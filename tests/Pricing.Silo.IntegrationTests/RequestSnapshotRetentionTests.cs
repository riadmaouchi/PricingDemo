using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Orleans.TestingHost;
using Quoting.Entities;
using Quoting.Grains;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Pricing.Silo.IntegrationTests;

public interface IKeptAsASnapshotForTests : IGrainWithGuidKey
{
    Task KeepAsync();

    Task<Guid?> RecallAsync();
}

public sealed class KeptAsASnapshotForTests(IRequestMemory memory) : Grain, IKeptAsASnapshotForTests
{
    public Task KeepAsync()
    {
        var requestedAt = new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
        var option = new QuotedOption(Guid.NewGuid(), "BTC", new DateOnly(2027, 1, 29), 60_000m, QuotedRight.Call);
        var request = new QuoteStream(this.GetPrimaryKey(), "client-1", option, 2m, requestedAt, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(2));
        return memory.KeepAsync(new KeptRequest(request.Snapshot(), [], requestedAt, true, []));
    }

    public Task<Guid?> RecallAsync() => Task.FromResult(memory.Recall()?.Request.RequestId);
}

public sealed class RequestSnapshotRetentionTests : IAsyncLifetime
{
    private static string valkeyConnection = string.Empty;
    private readonly RedisContainer valkey = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();
    private TestCluster? cluster;

    private sealed class SnapshotsOnValkey : ISiloConfigurator
    {
        public void Configure(ISiloBuilder silo) =>
            silo.AddQuoteStreamSnapshots().AddRedisGrainStorage(QuotingStorage.Name, storage => storage.ConfigurationOptions = ConfigurationOptions.Parse(valkeyConnection));
    }

    public async ValueTask InitializeAsync()
    {
        await valkey.StartAsync();
        valkeyConnection = valkey.GetConnectionString();
        cluster = new TestClusterBuilder(initialSilosCount: 1).AddSiloBuilderConfigurator<SnapshotsOnValkey>().Build();
        await cluster.DeployAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (cluster is not null)
        {
            await cluster.DisposeAsync();
        }

        await valkey.DisposeAsync();
    }

    [Fact]
    public async Task An_archived_request_kept_as_a_snapshot_comes_back_from_the_store_and_stays_there_only_for_the_retention()
    {
        var request = cluster!.GrainFactory.GetGrain<IKeptAsASnapshotForTests>(Guid.NewGuid());
        await request.KeepAsync();
        using var connection = await ConnectionMultiplexer.ConnectAsync(valkeyConnection);
        var serviceId = cluster.ServiceProvider.GetRequiredService<IOptions<ClusterOptions>>().Value.ServiceId;
        var key = QuoteRequestJournalRetentionInValkey.SnapshotKeyOf(serviceId, request.GetGrainId());
        connection.GetServer(connection.GetEndPoints()[0]).Keys(pattern: "*/state/*").Select(written => written.ToString()).ShouldBe([key]);

        await new QuoteRequestJournalRetentionInValkey(connection, Options.Create(new ClusterOptions { ServiceId = serviceId }))
            .KeepForAsync(request.GetGrainId(), TimeSpan.FromDays(7));
        await request.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken);

        (await request.RecallAsync()).ShouldBe(request.GetPrimaryKey());
        (await connection.GetDatabase().KeyTimeToLiveAsync(key)).ShouldNotBeNull().ShouldBeInRange(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(7));
    }
}
