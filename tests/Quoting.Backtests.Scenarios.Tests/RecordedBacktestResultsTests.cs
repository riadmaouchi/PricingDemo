using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Pricing.Adapters.Replay;
using Pricing.Contracts;
using Pricing.Grains;
using Pricing.UseCases;
using Quoting.Adapters;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtests.Scenarios.Tests;

public sealed class RecordedBacktestResultsTests
{
    private const string ToRecordAgain = "UPDATE_BACKTEST_RESULTS=1 dotnet test tests/Quoting.Backtests.Scenarios.Tests";
    private const double RelativeTolerance = 1e-6;

    private static readonly JsonSerializerOptions OneResultPerLine = new() { WriteIndented = true };

    private static readonly string RecordedFile = Path.Combine(RepositoryRoot(), "tests", "Quoting.Backtests.Scenarios.Tests", "recorded-results.json");

    private static readonly (string Name, AutoPricingRules Rules)[] QuotingRules =
    [
        ("half spread 1", new AutoPricingRules([new AutoPricingRule(null, 0m, 1, 0)])),
        ("half spread 3", new AutoPricingRules([new AutoPricingRule(null, 0m, 3, 0)])),
        ("half spread 1 leaning on the inventory", new AutoPricingRules([new AutoPricingRule(null, 0m, 1, 0, MaximumInventorySkewInTicks: 20, MaximumVegaSkewInTicks: 20)])),
        ("half spread 3, 1 for gold clients", new AutoPricingRules([new AutoPricingRule(null, 0m, 3, 0), new AutoPricingRule(null, 0m, 1, 0, ClientTier: "Gold")])),
    ];

    private readonly ReferenceMarket market = new();

    [Fact]
    public async Task The_backtests_give_the_results_recorded_in_the_repository()
    {
        var results = await ResultsAsync();
        if (Environment.GetEnvironmentVariable("UPDATE_BACKTEST_RESULTS") == "1")
        {
            await File.WriteAllTextAsync(RecordedFile, JsonSerializer.Serialize(results, OneResultPerLine) + "\n", TestContext.Current.CancellationToken);
        }

        var recorded = JsonSerializer.Deserialize<Dictionary<string, double>>(await File.ReadAllTextAsync(RecordedFile, TestContext.Current.CancellationToken)).ShouldNotBeNull();

        DifferencesBetween(recorded, results).ShouldBeEmpty($"the backtests no longer give the recorded results. If the change is meant, record them again and explain it in the pull request: {ToRecordAgain}");
    }

    [Theory]
    [InlineData("hits refused by the last look")]
    [InlineData("refused for NetDeltaTooLarge")]
    [InlineData("trades")]
    public async Task The_reference_market_meets_what_a_desk_meets(string outcome)
    {
        var results = await ResultsAsync();

        QuotingRules.ShouldContain(setting => results.GetValueOrDefault($"quoting, {setting.Name}, {outcome}") > 0, $"no request of the reference market ends with {outcome}");
    }

    private static IEnumerable<string> DifferencesBetween(Dictionary<string, double> recorded, SortedDictionary<string, double> results) =>
        recorded.Keys.Union(results.Keys).Order(StringComparer.Ordinal)
            .Where(name => !recorded.TryGetValue(name, out var was) || !results.TryGetValue(name, out var now) || Math.Abs(was - now) > RelativeTolerance * Math.Max(1, Math.Abs(was)))
            .Select(name => string.Create(CultureInfo.InvariantCulture, $"{name}: was {Shown(recorded, name)}, is {Shown(results, name)}"));

    private static string Shown(IReadOnlyDictionary<string, double> results, string name) =>
        results.TryGetValue(name, out var result) ? result.ToString(CultureInfo.InvariantCulture) : "missing";

    private async Task<SortedDictionary<string, double>> ResultsAsync()
    {
        var replay = new RecordedChainReplay(new ReplayRecordedChain(market, market, market, RecordedChainReplay.CadenceOf(new PricingGrainOptions())));
        var results = new SortedDictionary<string, double>(StringComparer.Ordinal);
        await AddValuationsAsync(replay, results);
        await AddQuotingAsync(replay, results);
        await AddHedgesAsync(results);
        return results;
    }

    private static async Task AddValuationsAsync(RecordedChainReplay replay, SortedDictionary<string, double> results)
    {
        var updates = (await replay.ReplayAsync(ReferenceMarket.Bitcoin, ReferenceMarket.Expiry, ReferenceMarket.Open, ReferenceMarket.Close, TestContext.Current.CancellationToken)).ShouldNotBeNull();
        var nextMinute = 0;
        foreach (var update in updates)
        {
            if (update.ValuedAt < ReferenceMarket.Open.AddMinutes(nextMinute))
            {
                continue;
            }

            Add(results, update, $"valuation, minute {nextMinute:00}");
            nextMinute++;
        }
    }

    private static void Add(SortedDictionary<string, double> results, OptionChainTheoreticalValuesUpdate update, string at)
    {
        results[$"{at}, spot"] = Rounded(update.SpotPrice);
        foreach (var index in (int[])[4, 10, 11, 17])
        {
            var line = update.Values.LineAt(index);
            var option = $"{at}, option {index:00}";
            results[$"{option}, theoretical value"] = Rounded(line.TheoreticalValue);
            results[$"{option}, delta"] = Rounded(line.Delta);
            results[$"{option}, vega"] = Rounded(line.Vega);
        }
    }

    private async Task AddQuotingAsync(RecordedChainReplay replay, SortedDictionary<string, double> results)
    {
        var comparison = (await new CompareQuotingRules(market, new RecordedValuationsOfTheReplay(replay, NullLogger<RecordedValuationsOfTheReplay>.Instance), new LiveQuotingOptions().ToLiveQuoting()).RunAsync(
            new QuotingRulesToCompare(
                ReferenceMarket.Bitcoin,
                ReferenceMarket.Open,
                ReferenceMarket.Close,
                TimeSpan.FromMilliseconds(500),
                new ClientTiers(new Dictionary<string, string> { [ReferenceMarket.GoldClient] = "Gold" }),
                [.. QuotingRules.Select(setting => setting.Rules)]),
            TestContext.Current.CancellationToken)).ShouldNotBeNull();

        results["quoting, requests without a market"] = comparison.WithoutAMarket;
        foreach (var ((name, _), report) in QuotingRules.Zip(comparison.Reports))
        {
            var setting = $"quoting, {name}";
            results[$"{setting}, trades"] = report.Trades.Count;
            results[$"{setting}, contracts"] = Rounded(report.Trades.Sum(trade => trade.Trade.Quantity));
            results[$"{setting}, hits refused by the last look"] = report.RefusedHits;
            results[$"{setting}, edge in dollars"] = Rounded(report.EdgeInDollars);
            results[$"{setting}, peak dollar delta"] = Rounded(report.PeakDollarDelta);
            results[$"{setting}, peak vega"] = Rounded(report.PeakVegaPerVolatilityPoint);
            foreach (var (horizon, dollars) in report.MarkOutInDollarsByHorizon)
            {
                results[$"{setting}, mark-out after {horizon / 1_000:00} s"] = Rounded(dollars);
            }

            foreach (var (refusal, count) in report.RiskRefusals)
            {
                results[$"{setting}, refused for {refusal}"] = count;
            }
        }
    }

    private async Task AddHedgesAsync(SortedDictionary<string, double> results)
    {
        var comparison = (await new CompareHedges(market).RunAsync(
            new HedgeToCompare(
                ReferenceMarket.Bitcoin,
                HedgeSide.Buy,
                20m,
                ReferenceMarket.Open,
                ReferenceMarket.Close,
                TimeSpan.FromSeconds(10),
                LimitPrice: null,
                [new HedgeSetting(SlicingStrategy.Twap), new HedgeSetting(SlicingStrategy.Vwap), new HedgeSetting(SlicingStrategy.Pov, 0.1m)]),
            TestContext.Current.CancellationToken)).ShouldNotBeNull();

        foreach (var hedge in comparison.Hedges)
        {
            var setting = $"hedge, {hedge.Setting.Strategy}";
            results[$"{setting}, filled"] = Rounded(hedge.Report.Filled);
            results[$"{setting}, average price"] = Rounded(hedge.Report.AveragePrice.ShouldNotBeNull());
            results[$"{setting}, slippage against the arrival"] = Rounded(hedge.Report.SlippageAgainstArrival.ShouldNotBeNull());
            results[$"{setting}, slippage against the time-weighted price"] = Rounded(hedge.Report.SlippageAgainstTimeWeightedPrice.ShouldNotBeNull());
            results[$"{setting}, slippage against the volume-weighted price"] = Rounded(hedge.Report.SlippageAgainstVolumeWeightedPrice.ShouldNotBeNull());
        }
    }

    private static double Rounded(double result) => Math.Round(result, 6);

    private static double Rounded(decimal result) => (double)decimal.Round(result, 6);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PricingDemo.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("PricingDemo.slnx not found above the test binaries.");
    }
}
