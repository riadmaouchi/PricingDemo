namespace MarketData.Entities;

public static class EdgePartitions
{
    public static FeederPair? OwnerOf(int partition, IReadOnlyCollection<FeederPair> livePairs) =>
        livePairs.Count == 0 ? null : livePairs.MaxBy(pair => ChainPartitions.PartitionOf($"{partition}/{pair.Number}", int.MaxValue));

    public static int ResponsibleMemberOf(string chainKey) => ChainPartitions.PartitionOf(chainKey, 2);

    public static IReadOnlyList<int> PartitionsOf(FeederPair pair, IReadOnlyCollection<FeederPair> livePairs, int partitionCount) =>
        [.. Enumerable.Range(0, partitionCount).Where(partition => OwnerOf(partition, livePairs) == pair)];
}

public readonly record struct ForwardedChain(string Venue, string ChainKey, DateTimeOffset NewestQuote);

public enum CopyDecision
{
    ForwardNow,
    CoverLater,
    Drop,
}

public sealed class HedgedForwarding<TCopy>(int memberOfPair, TimeSpan coverDelay)
{
    private readonly EdgeChainFilter forwarded = new();
    private readonly Dictionary<(string Venue, string ChainKey), (DateTimeOffset NewestQuote, DateTimeOffset CoverAt, TCopy Copy)> covering = [];

    public CopyDecision Receive(ForwardedChain chain, TCopy copy, DateTimeOffset now)
    {
        if (!forwarded.IsNewer(chain.Venue, chain.ChainKey, chain.NewestQuote))
        {
            return CopyDecision.Drop;
        }

        if (EdgePartitions.ResponsibleMemberOf(chain.ChainKey) == memberOfPair)
        {
            forwarded.Forwarded(chain.Venue, chain.ChainKey, chain.NewestQuote);
            return CopyDecision.ForwardNow;
        }

        if (covering.TryGetValue((chain.Venue, chain.ChainKey), out var waiting) && waiting.NewestQuote >= chain.NewestQuote)
        {
            return CopyDecision.Drop;
        }

        covering[(chain.Venue, chain.ChainKey)] = (chain.NewestQuote, now + coverDelay, copy);
        return CopyDecision.CoverLater;
    }

    public void SawForwarded(ForwardedChain chain)
    {
        forwarded.Forwarded(chain.Venue, chain.ChainKey, chain.NewestQuote);
        if (covering.TryGetValue((chain.Venue, chain.ChainKey), out var waiting) && waiting.NewestQuote <= chain.NewestQuote)
        {
            covering.Remove((chain.Venue, chain.ChainKey));
        }
    }

    public IReadOnlyList<TCopy> DueForCover(DateTimeOffset now)
    {
        var due = covering.Where(waiting => waiting.Value.CoverAt <= now).ToArray();
        foreach (var ((venue, chainKey), (newestQuote, _, _)) in due)
        {
            covering.Remove((venue, chainKey));
            forwarded.Forwarded(venue, chainKey, newestQuote);
        }

        return [.. due.Select(waiting => waiting.Value.Copy)];
    }

    public int Covering => covering.Count;
}
