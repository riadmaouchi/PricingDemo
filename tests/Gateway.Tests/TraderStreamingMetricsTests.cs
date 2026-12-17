using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Gateway.OptionChainStreaming;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Tests;

public sealed class TraderStreamingMetricsTests : IDisposable
{
    private readonly IMeterFactory meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
    private readonly MeterListener listener = new();
    private readonly ConcurrentQueue<(string Instrument, long Value, string? Kind)> recorded = new();

    public TraderStreamingMetricsTests()
    {
        listener.InstrumentPublished = (instrument, subscribed) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, meterFactory))
            {
                subscribed.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            string? kind = null;
            foreach (var tag in tags)
            {
                kind = tag.Key == "kind" ? tag.Value as string : kind;
            }

            recorded.Enqueue((instrument.Name, value, kind));
        });
        listener.Start();
    }

    public void Dispose() => listener.Dispose();

    private static TraderBoardMessage Message(TraderBoardMessageKind kind, OptionChainComposition? composition, int[] changed) =>
        new(kind, 2, 1, "BTC", "2026-12-25", 0, 60_000, 0, 1, 0.5, 60_100, false, false, composition, null, changed, []);

    [Fact]
    public void Streams_are_counted_open_and_closed()
    {
        var metrics = new TraderStreamingMetrics(meterFactory);

        metrics.RecordStreamOpened();
        metrics.RecordStreamClosed();

        recorded.ShouldBe([("gateway.trader.streams", 1, null), ("gateway.trader.streams", -1, null)]);
    }

    [Fact]
    public void A_snapshot_counts_every_option_of_the_chain_and_a_delta_only_the_options_that_changed()
    {
        var metrics = new TraderStreamingMetrics(meterFactory);
        var composition = new OptionChainComposition(["a", "b", "c"], [true, false, true], [1, 1, 2]);

        metrics.RecordMessageSent(Message(TraderBoardMessageKind.Snapshot, composition, []));
        metrics.RecordMessageSent(Message(TraderBoardMessageKind.Delta, null, [0, 2]));
        metrics.RecordMessageSent(Message(TraderBoardMessageKind.Snapshot, null, [1]));

        recorded.ShouldBe([
            ("gateway.trader.messages", 1, "snapshot"),
            ("gateway.trader.options_sent", 3, "snapshot"),
            ("gateway.trader.messages", 1, "delta"),
            ("gateway.trader.options_sent", 2, "delta"),
            ("gateway.trader.messages", 1, "snapshot"),
            ("gateway.trader.options_sent", 0, "snapshot"),
        ]);
    }
}
