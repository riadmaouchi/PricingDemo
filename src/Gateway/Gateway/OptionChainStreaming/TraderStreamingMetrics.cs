using System.Diagnostics.Metrics;

namespace Gateway.OptionChainStreaming;

public sealed class TraderStreamingMetrics
{
    private const string MeterName = "Gateway.Streaming";

    private readonly UpDownCounter<long> traderStreams;
    private readonly Counter<long> traderMessages;
    private readonly Counter<long> changedOptions;

    public TraderStreamingMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        traderStreams = meter.CreateUpDownCounter<long>("gateway.trader.streams", "{stream}", "Option chain streams open with traders");
        traderMessages = meter.CreateCounter<long>("gateway.trader.messages", "{message}", "Snapshot and delta messages sent to traders");
        changedOptions = meter.CreateCounter<long>("gateway.trader.options_sent", "{option}", "Option values sent to traders");
    }

    public void RecordStreamOpened() => traderStreams.Add(1);

    public void RecordStreamClosed() => traderStreams.Add(-1);

    public void RecordMessageSent(TraderBoardMessage message)
    {
        var kind = new KeyValuePair<string, object?>("kind", message.Kind == TraderBoardMessageKind.Snapshot ? "snapshot" : "delta");
        traderMessages.Add(1, kind);
        changedOptions.Add(message.Kind == TraderBoardMessageKind.Snapshot ? message.Composition?.OptionCount ?? 0 : message.ChangedOptionIndices.Length, kind);
    }
}
