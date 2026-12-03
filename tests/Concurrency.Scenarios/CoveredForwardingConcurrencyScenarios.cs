using MarketData.Entities;
using MarketData.UseCases.FeedSharing;
using Microsoft.Coyote.Specifications;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(CoveredForwarding<>))]
public static class CoveredForwardingConcurrencyScenarios
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 14, 30, 0, TimeSpan.Zero);

    public static async Task APartnerCoveringCopiesWhileItWatchesTheLinkSendsEachRoundOnceAtMost()
    {
        var chainKey = Enumerable.Range(0, 100).Select(index => $"UND{index}:2026-12-19").First(chain => EdgePartitions.ResponsibleMemberOf(chain) == 0);
        var partner = new CoveredForwarding<string>(memberOfPair: 1, TimeSpan.FromMilliseconds(50));
        var forwarded = new List<string>();
        var forwardedGate = new object();
        var round = new ForwardedChain("deribit", chainKey, Now.AddMilliseconds(120));

        var copies = Enumerable.Range(0, 2).Select(feeder => Task.Run(() =>
        {
            if (partner.Receive(round, $"copy from feeder {feeder}", Now) == CopyDecision.ForwardNow)
            {
                lock (forwardedGate)
                {
                    forwarded.Add($"copy from feeder {feeder}");
                }
            }
        }));
        var watching = Task.Run(() => partner.SawForwarded(round));
        var covering = Task.Run(() =>
        {
            foreach (var copy in partner.DueForCover(Now.AddMilliseconds(50)))
            {
                lock (forwardedGate)
                {
                    forwarded.Add(copy);
                }
            }
        });

        await Task.WhenAll(copies.Append(watching).Append(covering));
        foreach (var copy in partner.DueForCover(Now.AddSeconds(1)))
        {
            forwarded.Add(copy);
        }

        Specification.Assert(forwarded.Count <= 1, $"The partner sent the same round {forwarded.Count} times.");
    }
}
