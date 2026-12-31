using BenchmarkDotNet.Attributes;
using Quoting.Entities;

namespace Pricing.Benchmarks;

[MemoryDiagnoser]
public class DeskRiskBenchmarks
{
    private const int OptionsPerChain = 20;
    private static readonly StressLossLimit Limit = new(1_000_000_000m);

    private readonly UnitShocks shocks = new();
    private StressedChain[] held = [];
    private StressedChain[] trade = [];

    [Params(100, 1_000)]
    public int HeldOptions { get; set; }

    [GlobalSetup]
    public void HoldOptions()
    {
        var changes = StressGrid.Default.ListMoves().Select(move => move.SpotMoveInPercent * 12.5).ToArray();
        held =
        [
            .. Enumerable.Range(0, HeldOptions / OptionsPerChain).Select(chain => new StressedChain(
                new ChainGreeks(chain % 2 == 0 ? "BTC" : "ETH", new DateOnly(2027, 1, 1).AddDays(chain), 10_000m, 250m),
                [.. Enumerable.Range(0, OptionsPerChain).Select(option => new HeldUnits(Guid.NewGuid(), option - 10))])),
        ];
        foreach (var chain in held)
        {
            foreach (var units in chain.Units!)
            {
                shocks.Learn(chain.Greeks.UnderlyingSymbol, units.InstrumentId, changes);
            }
        }

        trade = [new StressedChain(held[0].Greeks, [held[0].Units![0]])];
    }

    [Benchmark]
    public string? DecideWhetherATradeIsWithinTheStressLimit() =>
        Limit.RefusalOf(
            DeskStress.Of(StressGrid.Default, held, shocks.ChangesOf).SumProfitAndLoss(),
            DeskStress.Of(StressGrid.Default, trade, shocks.ChangesOf).SumProfitAndLoss())?.ToString();
}
