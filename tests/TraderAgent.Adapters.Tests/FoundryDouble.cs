using System.Net;
using System.Text;
using System.Text.Json;

namespace TraderAgent.Adapters.Tests;

public sealed record FoundryCall(Uri Address, string? ApiKey, JsonElement Body);

public sealed class FoundryDouble : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> answers = [];

    public List<FoundryCall> Calls { get; } = [];

    public FoundryDouble Reads(string reading, string arguments) => Streams("tool_use", 20,
        $$$$"""{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"call-{{{{answers.Count}}}}","name":"{{{{reading}}}}","input":{}}}""",
        $$$$"""{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":{{{{JsonSerializer.Serialize(arguments)}}}}}}""");

    public FoundryDouble Writes(string text, string stopReason = "end_turn") => Streams(stopReason, 20,
        """{"type":"content_block_start","index":1,"content_block":{"type":"text","text":""}}""",
        $$$$"""{"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":{{{{JsonSerializer.Serialize(text)}}}}}}""");

    public FoundryDouble BreaksOffWhileAnswering()
    {
        answers.Enqueue(() => EventStream(StartOfTheMessage));
        return this;
    }

    public FoundryDouble WritesNothingAndDeclines(string creditToken)
    {
        answers.Enqueue(() => EventStream(
            StartOfTheMessage,
            $$$$"""{"type":"message_delta","delta":{"stop_reason":"refusal","stop_sequence":null,"stop_details":{"type":"refusal","category":"cyber","explanation":"declined","fallback_credit_token":"{{{{creditToken}}}}","fallback_has_prefill_claim":false}},"usage":{"output_tokens":1}}""",
            """{"type":"message_stop"}"""));
        return this;
    }

    public FoundryDouble NeverAnswers(CancellationTokenSource leaves)
    {
        answers.Enqueue(() =>
        {
            leaves.Cancel();
            throw new OperationCanceledException(leaves.Token);
        });
        return this;
    }

    public FoundryDouble Refuses(HttpStatusCode status)
    {
        answers.Enqueue(() => new HttpResponseMessage(status)
        {
            Content = new StringContent("""{"type":"error","error":{"type":"invalid_request_error","message":"refused"}}""", Encoding.UTF8, "application/json"),
        });
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = JsonElement.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        Calls.Add(new FoundryCall(request.RequestUri!, request.Headers.TryGetValues("x-api-key", out var keys) ? keys.Single() : null, body));
        return answers.Dequeue()();
    }

    private const string StartOfTheMessage =
        """{"type":"message_start","message":{"id":"message","type":"message","role":"assistant","model":"claude-opus-5-5","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":10,"cache_creation_input_tokens":100,"cache_read_input_tokens":1000,"output_tokens":1}}}""";

    private FoundryDouble Streams(string stopReason, int outputTokens, string startOfTheBlock, string contentOfTheBlock)
    {
        answers.Enqueue(() => EventStream(
            StartOfTheMessage,
            """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"c2lnbmVk"}}""",
            """{"type":"content_block_stop","index":0}""",
            startOfTheBlock,
            contentOfTheBlock,
            """{"type":"content_block_stop","index":1}""",
            $$$$"""{"type":"message_delta","delta":{"stop_reason":"{{{{stopReason}}}}","stop_sequence":null},"usage":{"output_tokens":{{{{outputTokens}}}}}}""",
            """{"type":"message_stop"}"""));
        return this;
    }

    private static HttpResponseMessage EventStream(params string[] events)
    {
        var stream = new StringBuilder();
        foreach (var data in events)
        {
            stream.Append("event: ").Append(JsonElement.Parse(data).GetProperty("type").GetString()).Append("\ndata: ").Append(data).Append("\n\n");
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(stream.ToString(), Encoding.UTF8, "text/event-stream") };
    }
}
