using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PricingParameters.Adapters.MarketSources;
using PricingParameters.Entities;

namespace PricingParameters.UseCases.Tests;

public sealed class CalibrateUnderlyingPricingParametersTests
{
    private readonly InMemoryUnderlyingPricingParameters store = new();

    private CalibrateUnderlyingPricingParameters CalibrationWith(double? impliedVolatility, double? riskFreeRate) =>
        new(
            new ImpliedVolatilityIndexStub(impliedVolatility),
            new RiskFreeRateStub(riskFreeRate),
            store,
            new SetUnderlyingPricingParameters(store, store, new FakeTimeProvider()));

    [Fact]
    public async Task Calibration_defines_then_revises_parameters_from_market_sources()
    {
        await CalibrationWith(0.55, 0.0425).ExecuteAsync(["BTC"], TestContext.Current.CancellationToken);

        var outcomes = await CalibrationWith(0.6, 0.04).ExecuteAsync(["BTC"], TestContext.Current.CancellationToken);

        var parameters = outcomes[0].Change.ShouldNotBeNull().Parameters.ShouldNotBeNull();
        parameters.Volatility.ShouldBe(0.6);
        parameters.RiskFreeRate.ShouldBe(0.04);
        parameters.Version.ShouldBe(2);
    }

    [Fact]
    public async Task Calibration_keeps_the_dividend_yield_a_trader_set()
    {
        var setParameters = new SetUnderlyingPricingParameters(store, store, new FakeTimeProvider());
        await setParameters.ExecuteAsync(new SetUnderlyingPricingParametersCommand("ETH", 0.7, 0.04, 0.015, null), TestContext.Current.CancellationToken);

        var outcomes = await CalibrationWith(0.65, 0.041).ExecuteAsync(["ETH"], TestContext.Current.CancellationToken);

        var parameters = outcomes[0].Change.ShouldNotBeNull().Parameters.ShouldNotBeNull();
        (parameters.Volatility, parameters.RiskFreeRate, parameters.DividendYield, parameters.Version).ShouldBe((0.65, 0.041, 0.015, 2));
    }

    [Fact]
    public void Every_pricing_parameters_use_case_is_registered_once_per_request()
    {
        var services = new ServiceCollection().AddPricingParametersUseCases();

        services.Select(service => (service.ServiceType, service.Lifetime)).ShouldBe(
            [
                (typeof(SetUnderlyingPricingParameters), ServiceLifetime.Scoped),
                (typeof(HoldExpiryPricingParameters), ServiceLifetime.Scoped),
                (typeof(BrowseUnderlyingPricingParameters), ServiceLifetime.Scoped),
                (typeof(CalibrateUnderlyingPricingParameters), ServiceLifetime.Scoped),
                (typeof(ReadDailyMarkets), ServiceLifetime.Scoped),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public async Task Calibration_reports_the_missing_market_data_instead_of_guessing()
    {
        var withoutRate = await CalibrationWith(0.55, null).ExecuteAsync(["BTC"], TestContext.Current.CancellationToken);
        var withoutVolatility = await CalibrationWith(null, 0.04).ExecuteAsync(["ETH"], TestContext.Current.CancellationToken);

        withoutRate[0].MissingMarketData.ShouldBe("risk-free rate");
        withoutVolatility[0].MissingMarketData.ShouldBe("implied volatility index");
        store.PublishedChanges.ShouldBeEmpty();
    }

    [Fact]
    public void Latest_published_fred_rate_is_read_skipping_holidays_without_observation()
    {
        const string csv = "observation_date,DGS3MO\n2026-11-20,4.25\n2026-11-23,4.31\n2026-11-24,\n";

        FredTreasuryBillRateSource.FindLatestPublishedRate(csv).ShouldNotBeNull().ShouldBe(0.0431, 1e-12);
    }

    [Fact]
    public void Realized_volatility_annualizes_the_sample_deviation_of_daily_log_returns()
    {
        double[] closes = [100, 110, 99, 108.9];
        var logReturns = new[] { Math.Log(1.1), Math.Log(0.9), Math.Log(1.1) };
        var mean = logReturns.Average();
        var expected = Math.Sqrt(logReturns.Sum(value => (value - mean) * (value - mean)) / 2 * 365);

        BinanceRealizedVolatilitySource.AnnualizedVolatilityOfDailyCloses(closes).ShouldNotBeNull().ShouldBe(expected, 1e-12);
    }

    [Fact]
    public void Realized_volatility_needs_at_least_two_returns() =>
        BinanceRealizedVolatilitySource.AnnualizedVolatilityOfDailyCloses([100, 101]).ShouldBeNull();

    [Fact]
    public void Constant_prices_have_no_realized_volatility() =>
        BinanceRealizedVolatilitySource.AnnualizedVolatilityOfDailyCloses([100, 100, 100, 100]).ShouldNotBeNull().ShouldBe(0);

    [Fact]
    public void Fred_payload_without_any_observation_gives_no_rate() =>
        FredTreasuryBillRateSource.FindLatestPublishedRate("observation_date,DGS3MO\n").ShouldBeNull();

    private sealed class ImpliedVolatilityIndexStub(double? volatility) : IImpliedVolatilityIndexSource
    {
        public Task<double?> FindCurrentImpliedVolatilityAsync(string underlyingSymbol, CancellationToken cancellationToken) => Task.FromResult(volatility);
    }

    private sealed class RiskFreeRateStub(double? rate) : IRiskFreeRateSource
    {
        public Task<double?> FindCurrentRiskFreeRateAsync(CancellationToken cancellationToken) => Task.FromResult(rate);
    }

    private async Task TraderSetsAsync(string underlying, PricingParametersHold hold)
    {
        var setParameters = new SetUnderlyingPricingParameters(store, store, new FakeTimeProvider());
        await setParameters.ExecuteAsync(
            new SetUnderlyingPricingParametersCommand(underlying, 0.9, 0.05, 0.01, null, hold, PricingParametersAuthor.TraderNamed("alice")),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Calibration_never_moves_a_volatility_the_desk_forces_and_still_calibrates_the_rate()
    {
        await TraderSetsAsync("SOL", new PricingParametersHold(ForcesVolatility: true, ForcesCarry: false));

        var outcomes = await CalibrationWith(0.6, 0.04).ExecuteAsync(["SOL"], TestContext.Current.CancellationToken);

        var parameters = outcomes[0].Change.ShouldNotBeNull().Parameters.ShouldNotBeNull();
        (parameters.Volatility, parameters.RiskFreeRate, parameters.DividendYield).ShouldBe((0.9, 0.04, 0.01));
        parameters.ForcesVolatility.ShouldBeTrue();
        (parameters.Origin, parameters.ChangedBy).ShouldBe((PricingParametersOrigin.Calibration, CalibrateUnderlyingPricingParameters.MarketCalibration.Name));
    }

    [Fact]
    public async Task Calibration_never_moves_a_carry_the_desk_forces_and_still_calibrates_the_volatility()
    {
        await TraderSetsAsync("XRP", new PricingParametersHold(ForcesVolatility: false, ForcesCarry: true));

        var outcomes = await CalibrationWith(0.6, 0.04).ExecuteAsync(["XRP"], TestContext.Current.CancellationToken);

        var parameters = outcomes[0].Change.ShouldNotBeNull().Parameters.ShouldNotBeNull();
        (parameters.Volatility, parameters.RiskFreeRate, parameters.DividendYield).ShouldBe((0.6, 0.05, 0.01));
        parameters.ForcesCarry.ShouldBeTrue();
    }

    [Fact]
    public async Task Calibration_leaves_untouched_an_underlying_whose_parameters_are_all_forced_and_says_so()
    {
        await TraderSetsAsync("DOGE", new PricingParametersHold(ForcesVolatility: true, ForcesCarry: true));

        var outcome = (await CalibrationWith(0.6, 0.04).ExecuteAsync(["DOGE"], TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        outcome.IsForcedByTheDesk.ShouldBeTrue();
        outcome.Change.ShouldBeNull();
        (await store.FindAsync("DOGE", TestContext.Current.CancellationToken)).ShouldNotBeNull().Version.ShouldBe(1);
    }
}
