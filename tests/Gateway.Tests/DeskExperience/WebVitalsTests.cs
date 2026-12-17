using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Gateway.Authentication;
using Gateway.DeskExperience;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Tests.DeskExperience;

public sealed class WebVitalsTests
{
    private static WebVitalMeasurement Lcp(double value = 1_850, string rating = "good") => new("LCP", value, rating);

    [Fact]
    public void A_batch_names_known_vitals_with_known_ratings_and_plausible_values()
    {
        WebVitalEndpoints.AreValid([Lcp(), new WebVitalMeasurement("CLS", 0.04, "good"), new WebVitalMeasurement("INP", 0, "poor")]).ShouldBeTrue();
        WebVitalEndpoints.AreValid([Lcp(WebVitalEndpoints.LongestPlausibleMilliseconds)]).ShouldBeTrue();

        WebVitalEndpoints.AreValid(null).ShouldBeFalse();
        WebVitalEndpoints.AreValid([]).ShouldBeFalse();
        WebVitalEndpoints.AreValid([.. Enumerable.Repeat(Lcp(), WebVitalEndpoints.MaximumMeasurements + 1)]).ShouldBeFalse();
        WebVitalEndpoints.AreValid([new WebVitalMeasurement("FID", 12, "good")]).ShouldBeFalse();
        WebVitalEndpoints.AreValid([Lcp(rating: "excellent")]).ShouldBeFalse();
        WebVitalEndpoints.AreValid([Lcp(-1)]).ShouldBeFalse();
        WebVitalEndpoints.AreValid([Lcp(double.NaN)]).ShouldBeFalse();
        WebVitalEndpoints.AreValid([Lcp(WebVitalEndpoints.LongestPlausibleMilliseconds + 1)]).ShouldBeFalse();
        WebVitalEndpoints.AreValid([null!]).ShouldBeFalse();
    }

    [Theory]
    [InlineData("CLS", "good")]
    [InlineData("FCP", "needs-improvement")]
    [InlineData("INP", "poor")]
    [InlineData("LCP", "good")]
    [InlineData("TTFB", "poor")]
    public void Every_core_web_vital_is_accepted_with_every_rating(string name, string rating) =>
        WebVitalEndpoints.AreValid([new WebVitalMeasurement(name, 120, rating)]).ShouldBeTrue();

    [Fact]
    public void A_full_batch_is_accepted_and_one_bad_measurement_refuses_the_whole_batch_with_what_is_expected()
    {
        WebVitalEndpoints.AreValid([.. Enumerable.Repeat(Lcp(), WebVitalEndpoints.MaximumMeasurements)]).ShouldBeTrue();
        WebVitalEndpoints.AreValid([Lcp(), Lcp(rating: "excellent")]).ShouldBeFalse();

        var refused = WebVitalEndpoints.Record(null!, [Lcp(), new WebVitalMeasurement("FID", 12, "good")]).ShouldBeOfType<BadRequest<string>>();

        refused.Value.ShouldBe("Between 1 and 20 measurements named CLS, FCP, INP, LCP, TTFB, rated good, needs-improvement, poor, with a value from 0 to 600000.");
    }

    [Fact]
    public void Each_measurement_of_a_valid_batch_is_recorded_with_its_metric_and_rating()
    {
        var meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
        var recorded = new ConcurrentQueue<(string Instrument, double Value, string? Metric, string? Rating)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, subscribed) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, meterFactory))
            {
                subscribed.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
        {
            string? metric = null;
            string? rating = null;
            foreach (var tag in tags)
            {
                metric = tag.Key == "metric" ? tag.Value as string : metric;
                rating = tag.Key == "rating" ? tag.Value as string : rating;
            }

            recorded.Enqueue((instrument.Name, value, metric, rating));
        });
        listener.Start();
        var metrics = new DeskExperienceMetrics(meterFactory);

        WebVitalEndpoints.Record(metrics, [Lcp(), new WebVitalMeasurement("INP", 240, "needs-improvement")]).ShouldBeOfType<NoContent>();
        WebVitalEndpoints.Record(metrics, [new WebVitalMeasurement("FID", 12, "good")]).ShouldBeOfType<BadRequest<string>>();

        recorded.ShouldBe([("desk.web_vitals", 1_850, "LCP", "good"), ("desk.web_vitals", 240, "INP", "needs-improvement")]);
    }

    [Fact]
    public void Web_vitals_are_a_desk_call_protected_against_forgery_and_never_redirected_to_sign_in() => BackendForFrontendAuthentication.IsCalledByTheDesk(new PathString(WebVitalEndpoints.Path)).ShouldBeTrue();
}
