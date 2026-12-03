using System.Diagnostics;

namespace Messaging;

public static class TraceContextPropagation
{
    public const string TraceParentHeader = "traceparent";
    public const string TraceStateHeader = "tracestate";

    public static readonly ActivitySource ActivitySource = new("Messaging");

    public static IReadOnlyDictionary<string, string> CaptureCurrentTraceHeaders()
    {
        var activity = Activity.Current;
        if (activity is null)
        {
            return new Dictionary<string, string>();
        }

        var headers = new Dictionary<string, string> { [TraceParentHeader] = activity.Id ?? string.Empty };
        if (!string.IsNullOrEmpty(activity.TraceStateString))
        {
            headers[TraceStateHeader] = activity.TraceStateString;
        }

        return headers;
    }

    public static Activity? StartProducerActivity(Topic topic, ActivityContext parent) =>
        ActivitySource.StartActivity($"{topic.Name} publish", ActivityKind.Producer, parent);

    public static Activity? StartConsumerActivity(Topic topic, IReadOnlyDictionary<string, string> headers)
    {
        headers.TryGetValue(TraceParentHeader, out var traceParent);
        headers.TryGetValue(TraceStateHeader, out var traceState);
        ActivityContext.TryParse(traceParent, traceState, out var parentContext);
        return ActivitySource.StartActivity($"{topic.Name} process", ActivityKind.Consumer, parentContext);
    }
}
