using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace Pricing.Grains.Tests;

public sealed class PricingEngineMetricsTests : IDisposable
{
    private readonly ServiceProvider services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener listener = new();
    private readonly List<(string Instrument, string? Unit, string? Description, double Value, string Tags)> measurements = [];
    private readonly PricingEngineMetrics metrics;

    public PricingEngineMetricsTests()
    {
        var meters = services.GetRequiredService<IMeterFactory>();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == PricingEngineMetrics.MeterName && ReferenceEquals(instrument.Meter.Scope, meters))
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument, value, tags));
        listener.SetMeasurementEventCallback<int>((instrument, value, tags, _) => Record(instrument, value, tags));
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, value, tags));
        listener.Start();
        metrics = new PricingEngineMetrics(meters);
    }

    private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) =>
        measurements.Add((instrument.Name, instrument.Unit, instrument.Description, value, string.Join(",", tags.ToArray().Select(tag => $"{tag.Key}={tag.Value}"))));

    public void Dispose()
    {
        listener.Dispose();
        services.Dispose();
    }

    [Fact]
    public void A_revaluation_counts_once_with_its_duration_and_the_age_of_its_spot_never_negative()
    {
        metrics.RecordRevaluation("BTC", TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(2));
        metrics.RecordRevaluation("ETH", TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(-1));

        measurements.ShouldBe(
        [
            ("pricing.chain.revaluations", "{revaluation}", "Option chain revaluations", 1, "underlying=BTC"),
            ("pricing.chain.revaluation.duration", "s", "Time to revalue a whole option chain", 0.25, "underlying=BTC"),
            ("pricing.spot.age", "s", "Age of the spot quote used by a revaluation", 2, "underlying=BTC"),
            ("pricing.chain.revaluations", "{revaluation}", "Option chain revaluations", 1, "underlying=ETH"),
            ("pricing.chain.revaluation.duration", "s", "Time to revalue a whole option chain", 0.1, "underlying=ETH"),
            ("pricing.spot.age", "s", "Age of the spot quote used by a revaluation", 0, "underlying=ETH"),
        ]);
    }

    [Fact]
    public void A_composite_spot_counts_its_publication_and_its_contributors()
    {
        metrics.RecordCompositeSpot("BTC", 3);

        measurements.ShouldBe(
        [
            ("pricing.composite_spot.publications", "{spot}", "Composite spots published to the option chains", 1, "underlying=BTC"),
            ("pricing.composite_spot.contributors", "{venue}", "Fresh venues contributing to a published composite spot", 3, "underlying=BTC"),
        ]);
    }

    [Fact]
    public void A_surface_comparison_records_its_calibration_and_the_error_and_arbitrages_of_each_model()
    {
        metrics.RecordSurfaceComparison("BTC", TimeSpan.FromMilliseconds(500), 0.01, 0.02, 4, 1);

        measurements.ShouldBe(
        [
            ("pricing.surface.calibration.duration", "s", "Time to calibrate the volatility surface of an underlying", 0.5, "underlying=BTC"),
            ("pricing.surface.volatility_error", "1", "Root mean square gap between model and market implied volatilities, by model", 0.01, "underlying=BTC,model=surface"),
            ("pricing.surface.volatility_error", "1", "Root mean square gap between model and market implied volatilities, by model", 0.02, "underlying=BTC,model=smiles"),
            ("pricing.surface.calendar_arbitrages", "{breach}", "Calendar arbitrages on the moneyness grid, by model", 1, "underlying=BTC,model=surface"),
            ("pricing.surface.calendar_arbitrages", "{breach}", "Calendar arbitrages on the moneyness grid, by model", 4, "underlying=BTC,model=smiles"),
        ]);
    }

    [Fact]
    public void A_model_outside_the_bid_ask_is_recorded_in_volatility_points()
    {
        metrics.RecordModelAgainstTheMarket("BTC", "smiles valuing today", 0.0025);

        measurements.ShouldBe([("pricing.model.outside_spread", "{volatility_point}", "Root mean square distance of a volatility model outside the bid-ask of the venues, by model", 0.25, "underlying=BTC,model=smiles valuing today")]);
    }

    [Fact]
    public void Desk_marks_changes_and_watchers_are_counted_by_underlying()
    {
        metrics.RecordDeskMarksChange("ETH", "large");
        metrics.RecordWatcherJoined("BTC");
        metrics.RecordWatcherLeft("BTC");

        measurements.ShouldBe(
        [
            ("pricing.desk_marks.changes", "{change}", "Desk volatility marks changes, by kind: small, large or expired", 1, "underlying=ETH,kind=large"),
            ("pricing.chain.watchers", "{watcher}", "Gateways watching an option chain", 1, "underlying=BTC"),
            ("pricing.chain.watchers", "{watcher}", "Gateways watching an option chain", -1, "underlying=BTC"),
        ]);
    }
}
