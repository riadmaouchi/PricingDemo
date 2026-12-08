using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Quoting.Grains;
using StackExchange.Redis;

namespace Pricing.Silo;

public sealed class QuoteRequestJournalRetentionInValkey(
    [FromKeyedServices(OrleansClusterMembership.ConnectionName)] IConnectionMultiplexer valkey,
    IOptions<ClusterOptions> cluster) : IQuoteRequestJournalRetention
{
    public static IReadOnlyList<string> JournalKeysOf(string serviceId, GrainId journaledGrain)
    {
        var journalId = journaledGrain.ToString();
        var slot = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(journalId)));
        var journal = $"{serviceId}/journaling:journal:{{{slot}}}:{Uri.EscapeDataString(journalId)}";
        return [$"{journal}:data", $"{journal}:metadata"];
    }

    public async Task KeepForAsync(GrainId request, TimeSpan retention)
    {
        var database = valkey.GetDatabase();
        await Task.WhenAll(JournalKeysOf(cluster.Value.ServiceId, request).Select(key => database.KeyExpireAsync(key, retention)));
    }
}
