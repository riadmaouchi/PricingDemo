using System.Diagnostics;

namespace Messaging.Tests;

public sealed class TraceContextPropagationTests
{
    private static readonly Topic Trades = new("quoting.trades-executed", DeliveryGuarantee.Durable, PayloadFormat.Json);

    [Fact]
    public void A_message_published_later_carries_the_trace_captured_when_it_was_decided()
    {
        using var listener = new ActivityListener();
        listener.ShouldListenTo = source => source.Name == "Messaging";
        listener.Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded;
        ActivitySource.AddActivityListener(listener);
        using var decision = new Activity("client hits the price").Start();
        var decided = decision.Context;
        decision.Stop();
        using var unrelated = new Activity("refresh timer").Start();

        using var publication = TraceContextPropagation.StartProducerActivity(Trades, decided).ShouldNotBeNull();
        var headers = TraceContextPropagation.CaptureCurrentTraceHeaders();

        publication.TraceId.ShouldBe(decided.TraceId);
        publication.ParentSpanId.ShouldBe(decided.SpanId);
        (publication.Kind, publication.OperationName).ShouldBe((ActivityKind.Producer, "quoting.trades-executed publish"));
        ActivityContext.Parse(headers[TraceContextPropagation.TraceParentHeader], null).TraceId.ShouldBe(decided.TraceId);
    }

    [Fact]
    public void Without_a_listener_no_publication_activity_is_created()
    {
        TraceContextPropagation.StartProducerActivity(Trades, new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded)).ShouldBeNull();
    }
}
