using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace TraderAgent.Adapters.Model;

public sealed partial class SimulatedModel : IChatClient
{
    public const string Name = "simulated";

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        await GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken);

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        yield return AnswerTo(messages.Last(), [.. (options?.Tools ?? []).Select(tool => tool.Name)]);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is not null ? null
        : serviceType == typeof(ChatClientMetadata) ? new ChatClientMetadata(Name, defaultModelId: Name)
        : serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose()
    {
    }

    private static ChatResponseUpdate AnswerTo(ChatMessage latest, IReadOnlyList<string> tools)
    {
        if (latest.Contents.OfType<FunctionResultContent>().FirstOrDefault() is { } result)
        {
            return Written($"Simulated model, no real one was asked. The desk answered: {result.Result}");
        }

        var asked = ToolAndArguments().Match(latest.Text);
        return asked.Success && tools.Contains(asked.Groups["tool"].Value) && ArgumentsOf(asked.Groups["arguments"].Value) is { } arguments
            ? new ChatResponseUpdate(ChatRole.Assistant, [new FunctionCallContent(Guid.NewGuid().ToString("N"), asked.Groups["tool"].Value, arguments)]) { FinishReason = ChatFinishReason.ToolCalls }
            : Written($$"""Simulated model, no real one was asked. Write the name of a tool and its arguments, for example describe_spot {"underlyingSymbol":"BTC"}. Tools: {{string.Join(", ", tools)}}.""");
    }

    private static ChatResponseUpdate Written(string text) => new(ChatRole.Assistant, text) { FinishReason = ChatFinishReason.Stop };

    private static Dictionary<string, object?>? ArgumentsOf(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, object?>>(json.Length == 0 ? "{}" : json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^(\[[^\]]*\] )?(?<tool>\w+)\s*(?<arguments>\{.*\})?\s*$", RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1_000)]
    private static partial Regex ToolAndArguments();
}
