using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using TraderAgent.Adapters.Model;

namespace TraderAgent.Adapters.Tests;

public sealed class TraderAgentMetricsTests
{
    [Fact]
    public void Every_measure_tells_its_unit_and_what_it_counts()
    {
        using var metering = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var meterFactory = metering.GetRequiredService<IMeterFactory>();
        using var listener = new MeterListener();
        var published = new List<Instrument>();
        listener.InstrumentPublished = (instrument, _) =>
        {
            if (instrument.Meter.Scope == meterFactory)
            {
                published.Add(instrument);
            }
        };
        listener.Start();

        _ = new TraderAgentMetrics(meterFactory);

        published.Select(instrument => (instrument.Name, instrument.Unit)).ShouldBe(
        [
            ("desk.agent.tokens", "{token}"),
            ("desk.agent.actions", "{action}"),
            ("desk.agent.refusals", "{refusal}"),
            ("desk.agent.events", "{event}"),
            ("desk.agent.switched-off", "{stop}"),
        ]);
        published.ShouldAllBe(instrument => !string.IsNullOrWhiteSpace(instrument.Description));
    }
}
