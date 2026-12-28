using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Gateway.DeskExperience;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Gateway.Tests.DeskExperience;

public sealed class ScreenDelaysTests
{
    private static ScreenDelayMeasurement Delay(double seconds = 0.2, string since = "valuation") => new(since, seconds);

    [Fact]
    public void A_batch_holds_plausible_delays_since_the_spot_or_the_valuation()
    {
        ScreenDelayEndpoints.AreValid([Delay(0), Delay(ScreenDelayEndpoints.LongestPlausibleSeconds), Delay(since: "spot")]).ShouldBeTrue();
        ScreenDelayEndpoints.AreValid([.. Enumerable.Repeat(Delay(), ScreenDelayEndpoints.MaximumMeasurements)]).ShouldBeTrue();

        ScreenDelayEndpoints.AreValid(null).ShouldBeFalse();
        ScreenDelayEndpoints.AreValid([]).ShouldBeFalse();
        ScreenDelayEndpoints.AreValid([null]).ShouldBeFalse();
        ScreenDelayEndpoints.AreValid([.. Enumerable.Repeat(Delay(), ScreenDelayEndpoints.MaximumMeasurements + 1)]).ShouldBeFalse();
        ScreenDelayEndpoints.AreValid([Delay(), Delay(since: "yesterday")]).ShouldBeFalse();
        ScreenDelayEndpoints.AreValid([Delay(since: null!)]).ShouldBeFalse();
        ScreenDelayEndpoints.AreValid([Delay(-0.001)]).ShouldBeFalse();
        ScreenDelayEndpoints.AreValid([Delay(double.NaN)]).ShouldBeFalse();
        ScreenDelayEndpoints.AreValid([Delay(ScreenDelayEndpoints.LongestPlausibleSeconds + 1)]).ShouldBeFalse();
    }

    [Fact]
    public void A_refused_batch_is_told_what_is_expected() =>
        ScreenDelayEndpoints.Record(null!, []).ShouldBeOfType<BadRequest<string>>()
            .Value.ShouldBe("Between 1 and 60 delays since spot or valuation, from 0 to 600 seconds.");

    [Fact]
    public void The_desk_reads_the_time_of_the_gateway_to_correct_its_own_clock()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(1_798_459_200_123));

        ScreenDelayEndpoints.TellTheTime(clock).ShouldBeOfType<Ok<GatewayTime>>().Value.ShouldBe(new GatewayTime(1_798_459_200_123));
    }

    [Fact]
    public void Each_delay_is_recorded_in_seconds_with_what_it_is_measured_from()
    {
        var meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
        var recorded = new ConcurrentQueue<(string Instrument, string? Unit, double Value, string Tags)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, subscribed) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, meterFactory))
            {
                subscribed.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
            recorded.Enqueue((instrument.Name, instrument.Unit, value, string.Join(',', tags.ToArray().Select(tag => $"{tag.Key}={tag.Value}")))));
        listener.Start();

        ScreenDelayEndpoints.Record(new DeskExperienceMetrics(meterFactory), [Delay(0.18), Delay(0.42, "spot")]).ShouldBeOfType<NoContent>();

        recorded.ShouldBe([("desk.screen_delay", "s", 0.18, "since=valuation"), ("desk.screen_delay", "s", 0.42, "since=spot")]);
    }
}
