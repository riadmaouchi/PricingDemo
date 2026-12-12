using ContainerReadiness;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Orleans.Journaling;
using Orleans.TestingHost;
using Quoting.Grains;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Pricing.Silo.IntegrationTests;

public interface IJournaledForTests : IGrainWithGuidKey
{
    Task RecordAsync(string value);
}

public sealed class JournaledForTests([FromKeyedServices("recorded")] IDurableValue<string?> recorded) : DurableGrain, IJournaledForTests
{
    public async Task RecordAsync(string value)
    {
        recorded.Value = value;
        await WriteStateAsync();
    }
}

public sealed class RequestJournalRetentionTests : IAsyncLifetime
{
    private static string valkeyConnection = string.Empty;
    private readonly RedisContainer valkey = new RedisBuilder("valkey/valkey:8.1").WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new ValkeyAnswersPing())).Build();
    private TestCluster? cluster;

    private sealed class JournalOnValkey : ISiloConfigurator
    {
        public void Configure(ISiloBuilder silo)
        {
            silo.AddQuoteStreamJournal().AddRedisJournalStorage(journal => journal.ConfigurationOptions = ConfigurationOptions.Parse(valkeyConnection));
            silo.Services.AddKeyedSingleton<IConnectionMultiplexer>(OrleansClusterMembership.ConnectionName, (_, _) => ConnectionMultiplexer.Connect(valkeyConnection));
        }
    }

    public async ValueTask InitializeAsync()
    {
        await valkey.StartAsync();
        valkeyConnection = valkey.GetConnectionString();
        cluster = new TestClusterBuilder(initialSilosCount: 1).AddSiloBuilderConfigurator<JournalOnValkey>().Build();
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
    public async Task An_archived_request_keeps_every_key_of_its_journal_only_for_the_retention()
    {
        var journaled = cluster!.GrainFactory.GetGrain<IJournaledForTests>(Guid.NewGuid());
        await journaled.RecordAsync("settled");
        using var connection = await ConnectionMultiplexer.ConnectAsync(valkeyConnection);
        var database = connection.GetDatabase();
        var serviceId = cluster.ServiceProvider.GetRequiredService<IOptions<ClusterOptions>>().Value.ServiceId;
        var keys = QuoteRequestJournalRetentionInValkey.JournalKeysOf(serviceId, journaled.GetGrainId());
        var written = connection.GetServer(connection.GetEndPoints()[0]).Keys(pattern: "*journal*").Select(key => key.ToString()).ToArray();
        written.ShouldBe(keys, ignoreOrder: true);

        await new QuoteRequestJournalRetentionInValkey(connection, Options.Create(new ClusterOptions { ServiceId = serviceId }))
            .KeepForAsync(journaled.GetGrainId(), TimeSpan.FromDays(7));

        foreach (var key in keys)
        {
            var timeToLive = await database.KeyTimeToLiveAsync(key);
            timeToLive.ShouldNotBeNull().ShouldBeInRange(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(7));
        }
    }
}
