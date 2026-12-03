using System.Text;

namespace MarketData.Entities;

public static class ChainPartitions
{
    private const uint OffsetBasis = 2166136261;
    private const uint Prime = 16777619;

    public static int PartitionOf(string chainKey, int partitionCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(partitionCount);
        var hash = OffsetBasis;
        foreach (var value in Encoding.UTF8.GetBytes(chainKey))
        {
            hash = unchecked((hash ^ value) * Prime);
        }

        return (int)(hash % (uint)partitionCount);
    }
}

public sealed class EdgeChainFilter
{
    private readonly Dictionary<(string Venue, string ChainKey), DateTimeOffset> forwardedUpTo = [];

    public bool IsNewer(string venue, string chainKey, DateTimeOffset newestVenueTimestamp) =>
        !forwardedUpTo.TryGetValue((venue, chainKey), out var forwarded) || newestVenueTimestamp > forwarded;

    public void Forwarded(string venue, string chainKey, DateTimeOffset newestVenueTimestamp)
    {
        if (IsNewer(venue, chainKey, newestVenueTimestamp))
        {
            forwardedUpTo[(venue, chainKey)] = newestVenueTimestamp;
        }
    }
}
