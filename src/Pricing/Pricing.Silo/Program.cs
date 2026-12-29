using Messaging.Transports;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Orleans.Journaling;
using Pricing.Adapters;
using Pricing.Grains;
using Pricing.Silo;
using Quoting.Grains;
using ServiceDefaults;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);
var role = builder.Configuration.SiloRoleOf();
builder.AddServiceDefaults();
builder.AddKeyedRedisClient(OrleansClusterMembership.ConnectionName);
builder.AddKeyedRedisClient(DeskStateStore.ConnectionName);
builder.AddMessagingTransport();
builder.AddReferenceDataOfThePricing();
if (role.Prices())
{
    builder.AddMarketDataOfThePricing();
    builder.Services.AddPricingGrainServices(builder.Configuration);
}

if (role.Quotes())
{
    builder.Services.AddQuotingGrainServices(builder.Configuration);
}

builder.Services.AddSingleton<IQuoteRequestJournalRetention>(services => new QuoteRequestJournalRetentionInValkey(
    services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName),
    services.GetRequiredService<IOptions<ClusterOptions>>()));
var requestJournalConnection = builder.Configuration.GetConnectionString(DeskStateStore.ConnectionName);
var requestMemory = builder.Configuration.GetValue($"{QuotingGrainOptions.ConfigurationSectionName}:RequestMemory", RequestMemoryKind.Journal);
builder.UseOrleans(silo =>
{
    silo.AddActivityPropagation();
    silo.HostOnlyTheGrainsOf(role, typeof(QuoteStreamGrain).Assembly);
    if (requestMemory == RequestMemoryKind.Snapshot)
    {
        silo.AddQuoteStreamSnapshots();
    }
    else
    {
        silo.AddQuoteStreamJournal().AddRedisJournalStorage(journal =>
            journal.ConfigurationOptions = ConfigurationOptions.Parse(requestJournalConnection ?? throw new InvalidOperationException($"Connection string {DeskStateStore.ConnectionName} is missing.")));
    }

    if (KubernetesEnvironment.IsRunningInCluster())
    {
        silo.UseKubernetesHosting();
    }
});

var app = builder.Build();
app.MapDefaultEndpoints();
await app.RunAsync();
