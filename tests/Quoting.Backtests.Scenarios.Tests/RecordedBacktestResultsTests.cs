using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Pricing.Adapters.Replay;
using Pricing.Contracts;
using Pricing.Entities;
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

    [Fact]
    public async Task The_hedge_of_the_worst_loss_leaves_less_to_lose_than_the_delta_hedge_and_loses_less_in_the_shock()
    {
        var results = await ResultsAsync();

        const string sold = "hedge of a strangle sold before the shock";
        results[$"{sold}, the underlying, worst loss"].ShouldBeLessThanOrEqualTo(results[$"{sold}, the delta, worst loss"]);
        results[$"{sold}, an option, worst loss"].ShouldBeLessThan(results[$"{sold}, the underlying, worst loss"] / 2);
        results[$"{sold}, an option, profit and loss"].ShouldBeGreaterThan(results[$"{sold}, the delta, profit and loss"]);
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
        AddHedgesOfTheWorstLoss(results);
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

    private void AddHedgesOfTheWorstLoss(SortedDictionary<string, double> results)
    {
        const decimal sold = 10m;
        const int callStep = 7;
        const int putStep = 3;
        var grid = StressGrid.Default;
        var (before, after) = (ReferenceMarket.Open, ReferenceMarket.Open.AddMinutes(5));
        var (call, put) = (market.ChangesOf(callStep, OptionRight.Call, before, grid), market.ChangesOf(putStep, OptionRight.Put, before, grid));
        var spot = market.SpotOf(before);
        var hedging = new StressHedging(grid, [.. call.Zip(put, (ofTheCall, ofThePut) => -sold * (decimal)(ofTheCall + ofThePut))], (double)spot);
        var dollarDelta = -sold * spot * (decimal)(market.DeltaOf(callStep, OptionRight.Call, before) + market.DeltaOf(putStep, OptionRight.Put, before));
        var optionsOnTheScreen = Enumerable.Range(0, 11).SelectMany(step => new[] { (Step: step, Right: OptionRight.Call), (Step: step, Right: OptionRight.Put) })
            .ToDictionary(option => new Guid(option.Step, (short)option.Right, 7, new byte[8]));
        var candidates = optionsOnTheScreen.Select(option => new HedgingOption(option.Key, ReferenceMarket.Expiry, market.ChangesOf(option.Value.Step, option.Value.Right, before, grid), 10, 1m, 10m));

        foreach (var (name, hedge) in new[]
        {
            ("none", hedging.None),
            ("the delta", hedging.WithTheDeltaOnly(dollarDelta)),
            ("the underlying", hedging.WithTheUnderlyingOnly()),
            ("an option", hedging.Ranked(candidates, 1).Single()),
        })
        {
            var setting = $"hedge of a strangle sold before the shock, {name}";
            results[$"{setting}, worst loss"] = Rounded(hedge.WorstLoss);
            results[$"{setting}, profit and loss"] = Rounded(
                (-sold * (MadeBy(callStep, OptionRight.Call) + MadeBy(putStep, OptionRight.Put)))
                + (hedge.Option is { } option ? hedge.OptionUnits * MadeBy(optionsOnTheScreen[option.OptionId].Step, optionsOnTheScreen[option.OptionId].Right) : 0m)
                + (hedge.UnderlyingUnits * (market.SpotOf(after) - spot))
                - hedge.Cost);
        }

        decimal MadeBy(int step, OptionRight right) => (decimal)(market.FairOf(step, right, after) - market.FairOf(step, right, before));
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
