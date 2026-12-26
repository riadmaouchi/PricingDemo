using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using TraderAgent.Adapters.Actions;
using TraderAgent.Adapters.Readings;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Model;

public sealed partial class ClaudeDeskAssistant(
    IChatClient model,
    IReadOnlyList<AIFunction> readings,
    ProposeAction proposing,
    TraderPolicies policies,
    TraderAgentOptions options,
    TraderAgentMetrics metrics,
    TimeProvider timeProvider,
    ILogger<ClaudeDeskAssistant> logger) : IDeskAssistant
{
    public async IAsyncEnumerable<AnswerStep> AnswerAsync(AssistantTurn turn, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var actions = new AssistantActions(proposing, turn.Trader, metrics);
        var policy = await policies.OfAsync(turn.Trader.Id);
        IReadOnlyList<AIFunction> proposals = [.. DeskReadingFunctions.Over(actions).Where(action => AssistantActions.IsOffered(action.Name, policy))];
        IReadOnlyList<AIFunction> tools = [.. readings, .. proposals];
        var instructions = AssistantInstructions.For(proposals.Count > 0);
        var agentRevision = RevisionOf(options.Model, instructions, tools);
        using var budgeted = new BudgetedChatClient(model, turn, options.Model, options.MostOutputTokensPerModelCall, metrics);
        using var invoking = new FunctionInvokingChatClient(budgeted) { FunctionInvoker = ReadTheDeskAsync, AllowConcurrentInvocation = true };
        var agent = invoking.AsAIAgent(AgentOptions(instructions, tools));
        var session = KeptConversation.SessionOf(turn.Conversation, agentRevision) is { } kept
            ? await agent.DeserializeSessionAsync(kept, cancellationToken: cancellationToken)
            : await agent.CreateSessionAsync(cancellationToken);

        ChatFinishReason? lastFinish = null;
        AnswerEnding? refusal = null;
        await using var updates = agent.RunStreamingAsync(AskedNow(turn), session, cancellationToken: cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (refusal is null)
        {
            try
            {
                if (!await updates.MoveNextAsync())
                {
                    break;
                }
            }
            catch (ModelCallRefusedException refused)
            {
                refusal = refused.Ending;
                continue;
            }
            catch (Exception exception) when (exception is AnthropicException or HttpRequestException or IOException)
            {
                LogModelUnavailable(exception, options.Model);
                refusal = AnswerEnding.ModelUnavailable;
                continue;
            }

            lastFinish = updates.Current.FinishReason ?? lastFinish;
            foreach (var step in StepsOf(updates.Current))
            {
                yield return step;
            }
        }

        var ending = refusal ?? EndingOf(lastFinish);
        yield return new AssistantFinished(
            ending,
            ending == AnswerEnding.Answered
                ? new KeptConversation(agentRevision, await agent.SerializeSessionAsync(session, cancellationToken: cancellationToken)).ToString()
                : null);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The model {Model} could not answer a trader")]
    private partial void LogModelUnavailable(Exception exception, string model);

    private ChatMessage AskedNow(AssistantTurn turn) =>
        new(ChatRole.User, string.Create(CultureInfo.InvariantCulture, $"[{timeProvider.GetUtcNow():yyyy-MM-ddTHH:mm:ssZ}] {turn.Question.Text}"));

    private ChatClientAgentOptions AgentOptions(string instructions, IReadOnlyList<AIFunction> tools) =>
        new()
        {
            Name = "desk-assistant",
            ChatOptions = new ChatOptions
            {
                Instructions = instructions,
                Tools = [.. tools],
                Reasoning = new ReasoningOptions { Effort = options.Effort },
                RawRepresentationFactory = _ => new MessageCreateParams
                {
                    Model = options.Model,
                    MaxTokens = options.MostOutputTokensPerModelCall,
                    Messages = [],
                    CacheControl = new BetaCacheControlEphemeral(),
                },
            },
        };

    private static async ValueTask<object?> ReadTheDeskAsync(FunctionInvocationContext reading, CancellationToken cancellationToken)
    {
        try
        {
            return await reading.Function.InvokeAsync(reading.Arguments, cancellationToken);
        }
        catch (ReadingUnavailableException unavailable)
        {
            return $"Unavailable: {unavailable.Message}";
        }
    }

    private static IEnumerable<AnswerStep> StepsOf(AgentResponseUpdate update)
    {
        foreach (var content in update.Contents)
        {
            switch (content)
            {
                case TextContent { Text.Length: > 0 } written:
                    yield return new AnswerText(written.Text);
                    break;
                case FunctionCallContent call:
                    yield return new DeskRead(call.Name);
                    break;
            }
        }
    }

    private static AnswerEnding EndingOf(ChatFinishReason? finish) =>
        finish == ChatFinishReason.Stop ? AnswerEnding.Answered
        : finish == ChatFinishReason.ContentFilter ? AnswerEnding.DeclinedByTheModel
        : AnswerEnding.CutShort;

    private static string RevisionOf(string model, string instructions, IReadOnlyList<AIFunction> tools)
    {
        var definition = new StringBuilder(model).Append('\n').Append(instructions);
        foreach (var reading in tools)
        {
            definition.Append('\n').Append(reading.Name).Append('\n').Append(reading.Description).Append('\n').Append(JsonSerializer.Serialize(reading.JsonSchema));
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(definition.ToString())))[..16];
    }
}
