using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Globalization;
using Pricing.Contracts;
using Pricing.Entities;
using Quoting.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class RefreshDelayUnderLoadTests(PricingClusterFixture fixture)
{
    public const string ScenarioVariable = "PRICING_LOAD_SCENARIO";
    private const string Underlying = "RFSLOAD";
    private const int OptionCount = 200;
    private const int RequestCount = 100;
    private static readonly TimeSpan StormDuration = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SpotMoveInterval = TimeSpan.FromMilliseconds(5);
    private const double RefreshDelayBudgetInMilliseconds = 25;

    private static double PercentileOf(List<double> values, double percentile)
    {
        if (values.Count == 0)
        {
            return double.NaN;
        }

        values.Sort();
        return values[Math.Min(values.Count - 1, (int)Math.Ceiling(percentile * values.Count) - 1)];
    }

    [Fact]
    public async Task Requests_keep_quoting_close_behind_their_chain_during_a_revaluation_storm()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(ScenarioVariable) == "1", $"Load scenario, run with {ScenarioVariable}=1");
        var refreshDelays = new ConcurrentQueue<double>();
        var revaluations = new ConcurrentQueue<double>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Name is "quoting.refresh_delay" or "pricing.chain.revaluation.duration")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((instrument, seconds, _, _) =>
            (instrument.Name == "quoting.refresh_delay" ? refreshDelays : revaluations).Enqueue(seconds * 1_000));
        listener.Start();

        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime.AddDays(30));
        var ticks = new PremiumTickSchedule(5, [], IsQuotedInUnderlying: false);
        var options = Enumerable.Range(0, OptionCount)
            .Select(index => new ListedOption(Guid.NewGuid(), index % 2 == 0 ? OptionRight.Call : OptionRight.Put, 40_000 + (Math.Floor(index / 2.0) * 400), ticks))
            .ToArray();
        ListedChainsForTests.Shared.List(new OptionChain(new OptionChainKey(Underlying, expiry), options, OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define(Underlying, new UnderlyingPricingParameters(0.55, 0.04, 0, Version: 1));
        var underlying = fixture.Cluster.GrainFactory.GetGrain<IUnderlyingGrain>(Underlying);
        await underlying.QuoteVenueSpotAsync("deribit", 60_000, TestClock.Current.GetUtcNow());
        await Task.WhenAll(options.Take(RequestCount).Select((option, index) =>
            fixture.Cluster.GrainFactory.GetGrain<IQuoteStreamGrain>(Guid.NewGuid()).OpenAsync(new StreamRequest(
                $"load-client-{index}", option.OptionId, Underlying, expiry, (decimal)option.Strike, option.Right == OptionRight.Call ? "Call" : "Put", 1m))));
        while (!refreshDelays.IsEmpty)
        {
            refreshDelays.TryDequeue(out _);
        }

        using var storm = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        storm.CancelAfter(StormDuration);
        var moves = 0;
        try
        {
            while (true)
            {
                await underlying.QuoteVenueSpotAsync("deribit", 60_000 + (moves % 50), TestClock.Current.GetUtcNow());
                moves++;
                await Task.Delay(SpotMoveInterval, storm.Token);
            }
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            TestContext.Current.SendDiagnosticMessage($"revaluation storm over after {moves} spot moves");
        }

        var delays = refreshDelays.ToList();
        var revaluationTimes = revaluations.ToList();
        var report = string.Create(
            CultureInfo.InvariantCulture,
            $"{RequestCount} requests on {OptionCount} options, {moves} spot moves in {StormDuration.TotalSeconds} s: refresh delay p50 {PercentileOf(delays, 0.5):F1} ms, p95 {PercentileOf(delays, 0.95):F1} ms, p99 {PercentileOf(delays, 0.99):F1} ms over {delays.Count} quotes; chain revaluation p50 {PercentileOf(revaluationTimes, 0.5):F2} ms, p95 {PercentileOf(revaluationTimes, 0.95):F2} ms over {revaluationTimes.Count} revaluations");
        TestContext.Current.SendDiagnosticMessage(report);
        if (Environment.GetEnvironmentVariable("PRICING_LOAD_REPORT") is { Length: > 0 } reportPath)
        {
            await File.WriteAllTextAsync(reportPath, report, TestContext.Current.CancellationToken);
        }

        delays.Count.ShouldBeGreaterThan(0);
        PercentileOf(delays, 0.95).ShouldBeLessThan(RefreshDelayBudgetInMilliseconds, report);
    }
}
