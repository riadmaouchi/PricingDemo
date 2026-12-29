using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using StackExchange.Redis;

namespace Quoting.Grains;

public sealed class QuoteRequestJournalRetentionInValkey(
    IConnectionMultiplexer valkey,
    IOptions<ClusterOptions> cluster) : IQuoteRequestJournalRetention
{
    public static IReadOnlyList<string> JournalKeysOf(string serviceId, GrainId journaledGrain)
    {
        var journalId = journaledGrain.ToString();
        var slot = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(journalId)));
        var journal = $"{serviceId}/journaling:journal:{{{slot}}}:{Uri.EscapeDataString(journalId)}";
        return [$"{journal}:data", $"{journal}:metadata"];
    }

    public static string SnapshotKeyOf(string serviceId, GrainId request) => $"{serviceId}/state/{request}/{SnapshotRequestMemory.SnapshotName}";

    public async Task KeepForAsync(GrainId request, TimeSpan retention)
    {
        var database = valkey.GetDatabase();
        string[] keys = [.. JournalKeysOf(cluster.Value.ServiceId, request), SnapshotKeyOf(cluster.Value.ServiceId, request)];
        await Task.WhenAll(keys.Select(key => database.KeyExpireAsync(key, retention)));
    }
}
