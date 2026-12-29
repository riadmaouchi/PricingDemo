using BenchmarkDotNet.Attributes;
using MarketData.UseCases;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class PublicationRoundBenchmarks
{
    private static readonly TimeSpan BrokerAnswer = TimeSpan.FromMilliseconds(5);
    private int[] chains = [];

    [Params(40)]
    public int ChangedChains { get; set; }

    [GlobalSetup]
    public void ChangeTheChains() => chains = [.. Enumerable.Range(0, ChangedChains)];

    [Benchmark(Baseline = true, Description = "Each chain waits for the answer to the one before")]
    public async Task<int> PublishOneAfterTheOther()
    {
        var published = 0;
        foreach (var chain in chains)
        {
            published += await AnsweredByTheBrokerAsync(chain) ? 1 : 0;
        }

        return published;
    }

    [Benchmark(Description = "The round leaves together once the broker has answered the first chain")]
    public async Task<int> PublishTheRoundTogether() =>
        chains.Length - (await PublicationRound.PublishAsync(chains, AnsweredByTheBrokerAsync)).Count;

    private static async ValueTask<bool> AnsweredByTheBrokerAsync(int chain)
    {
        await Task.Delay(BrokerAnswer);
        return chain >= 0;
    }
}
