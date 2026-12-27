using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using TraderAgent.Adapters.Model;

namespace TraderAgent.Adapters.Tests;

internal sealed class CountedMeasurements : IDisposable
{
    private readonly ServiceProvider metering = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener listener = new();
    private readonly List<string> counted = [];
    private readonly Dictionary<string, long> observed = [];

    public CountedMeasurements()
    {
        var meterFactory = metering.GetRequiredService<IMeterFactory>();
        listener.InstrumentPublished = (instrument, listening) =>
        {
            if (instrument.Meter.Scope == meterFactory)
            {
                listening.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, count, tags, _) =>
        {
            if (instrument.IsObservable)
            {
                observed[instrument.Name] = count;
                return;
            }

            counted.Add($"{instrument.Name} {count} {string.Join(' ', tags.ToArray().Select(tag => $"{tag.Key}={tag.Value}"))}");
        });
        listener.Start();
        Metrics = new TraderAgentMetrics(meterFactory);
    }

    public TraderAgentMetrics Metrics { get; }

    public IReadOnlyList<string> Counted => counted;

    public long Observed(string instrument)
    {
        listener.RecordObservableInstruments();
        return observed[instrument];
    }

    public void Dispose()
    {
        listener.Dispose();
        metering.Dispose();
    }
}
