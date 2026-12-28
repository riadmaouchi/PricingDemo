using System.Diagnostics.Metrics;

namespace Pricing.Grains;

public sealed class PricingEngineMetrics
{
    private const string UnderlyingTag = "underlying";

    public const string MeterName = "Pricing.Engine";

    private readonly Counter<long> chainRevaluations;
    private readonly Histogram<double> chainRevaluationDuration;
    private readonly Histogram<int> compositeSpotContributors;
    private readonly Counter<long> compositeSpotPublications;
    private readonly Histogram<double> spotAgeAtRevaluation;
    private readonly UpDownCounter<long> chainWatchers;
    private readonly Histogram<double> surfaceCalibrationDuration;
    private readonly Histogram<double> volatilityError;
    private readonly Histogram<int> calendarArbitrages;
    private readonly Counter<long> deskMarksChanges;
    private readonly Histogram<double> modelOutsideTheSpread;

    public PricingEngineMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        chainRevaluations = meter.CreateCounter<long>("pricing.chain.revaluations", "{revaluation}", "Option chain revaluations");
        chainRevaluationDuration = meter.CreateHistogram<double>("pricing.chain.revaluation.duration", "s", "Time to revalue a whole option chain");
        compositeSpotContributors = meter.CreateHistogram<int>("pricing.composite_spot.contributors", "{venue}", "Fresh venues contributing to a published composite spot");
        compositeSpotPublications = meter.CreateCounter<long>("pricing.composite_spot.publications", "{spot}", "Composite spots published to the option chains");
        spotAgeAtRevaluation = meter.CreateHistogram<double>("pricing.spot.age", "s", "Age of the spot quote used by a revaluation");
        chainWatchers = meter.CreateUpDownCounter<long>("pricing.chain.watchers", "{watcher}", "Gateways watching an option chain");
        surfaceCalibrationDuration = meter.CreateHistogram<double>("pricing.surface.calibration.duration", "s", "Time to calibrate the volatility surface of an underlying");
        volatilityError = meter.CreateHistogram<double>("pricing.surface.volatility_error", "1", "Root mean square gap between model and market implied volatilities, by model");
        modelOutsideTheSpread = meter.CreateHistogram<double>("pricing.model.outside_spread", "{volatility_point}", "Root mean square distance of a volatility model outside the bid-ask of the venues, by model");
        deskMarksChanges = meter.CreateCounter<long>("pricing.desk_marks.changes", "{change}", "Desk volatility marks changes, by kind: small, large or expired");
        calendarArbitrages = meter.CreateHistogram<int>("pricing.surface.calendar_arbitrages", "{breach}", "Calendar arbitrages on the moneyness grid, by model");
    }

    public void RecordRevaluation(string underlyingSymbol, TimeSpan duration, TimeSpan spotAge)
    {
        var underlying = new KeyValuePair<string, object?>(UnderlyingTag, underlyingSymbol);
        chainRevaluations.Add(1, underlying);
        chainRevaluationDuration.Record(duration.TotalSeconds, underlying);
        spotAgeAtRevaluation.Record(Math.Max(0, spotAge.TotalSeconds), underlying);
    }

    public void RecordCompositeSpot(string underlyingSymbol, int contributorCount)
    {
        var underlying = new KeyValuePair<string, object?>(UnderlyingTag, underlyingSymbol);
        compositeSpotPublications.Add(1, underlying);
        compositeSpotContributors.Record(contributorCount, underlying);
    }

    public void RecordSurfaceComparison(string underlyingSymbol, TimeSpan calibration, double surfaceError, double smilesError, int smileArbitrages, int surfaceArbitrages)
    {
        var underlying = new KeyValuePair<string, object?>(UnderlyingTag, underlyingSymbol);
        var surface = new KeyValuePair<string, object?>("model", "surface");
        var smiles = new KeyValuePair<string, object?>("model", "smiles");
        surfaceCalibrationDuration.Record(calibration.TotalSeconds, underlying);
        volatilityError.Record(surfaceError, underlying, surface);
        volatilityError.Record(smilesError, underlying, smiles);
        calendarArbitrages.Record(surfaceArbitrages, underlying, surface);
        calendarArbitrages.Record(smileArbitrages, underlying, smiles);
    }

    public void RecordModelAgainstTheMarket(string underlyingSymbol, string model, double volatilityOutsideTheSpread) =>
        modelOutsideTheSpread.Record(volatilityOutsideTheSpread * 100, new KeyValuePair<string, object?>(UnderlyingTag, underlyingSymbol), new KeyValuePair<string, object?>("model", model));

    public void RecordDeskMarksChange(string underlyingSymbol, string kind) =>
        deskMarksChanges.Add(1, new KeyValuePair<string, object?>(UnderlyingTag, underlyingSymbol), new KeyValuePair<string, object?>("kind", kind));

    public void RecordWatcherJoined(string underlyingSymbol) => chainWatchers.Add(1, new KeyValuePair<string, object?>(UnderlyingTag, underlyingSymbol));

    public void RecordWatcherLeft(string underlyingSymbol) => chainWatchers.Add(-1, new KeyValuePair<string, object?>(UnderlyingTag, underlyingSymbol));
}
