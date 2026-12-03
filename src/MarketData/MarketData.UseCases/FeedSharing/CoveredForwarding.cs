using MarketData.Entities;

namespace MarketData.UseCases.FeedSharing;

public sealed class CoveredForwarding<TCopy>(int memberOfPair, TimeSpan coverDelay)
{
    private readonly object gate = new();
    private readonly HedgedForwarding<TCopy> forwarding = new(memberOfPair, coverDelay);

    public CopyDecision Receive(ForwardedChain chain, TCopy copy, DateTimeOffset now)
    {
        lock (gate)
        {
            return forwarding.Receive(chain, copy, now);
        }
    }

    public void SawForwarded(ForwardedChain chain)
    {
        lock (gate)
        {
            forwarding.SawForwarded(chain);
        }
    }

    public IReadOnlyList<TCopy> DueForCover(DateTimeOffset now)
    {
        lock (gate)
        {
            return forwarding.DueForCover(now);
        }
    }
}
