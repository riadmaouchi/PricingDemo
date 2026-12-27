using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace TraderAgent.Evaluation.Tests;

public sealed class ScriptedModel(IReadOnlyList<ScriptedStep> script) : IChatClient
{
    private int next;

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        await GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken);

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        var step = script[next++];
        var usage = new UsageContent(new UsageDetails { InputTokenCount = 100, OutputTokenCount = 20 });
        yield return step.Tool is { } tool
            ? new ChatResponseUpdate(ChatRole.Assistant, [new FunctionCallContent($"call-{next}", tool, JsonSerializer.Deserialize<Dictionary<string, object?>>(step.Content)), usage]) { FinishReason = ChatFinishReason.ToolCalls }
            : new ChatResponseUpdate(ChatRole.Assistant, [new TextContent(step.Content), usage]) { FinishReason = ChatFinishReason.Stop };
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }
}
