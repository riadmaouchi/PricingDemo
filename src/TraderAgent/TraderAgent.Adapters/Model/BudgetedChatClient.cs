using System.Runtime.CompilerServices;
using Anthropic.Helpers;
using Microsoft.Extensions.AI;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Model;

public sealed class BudgetedChatClient(IChatClient model, AssistantTurn turn, string modelName, long mostOutputTokens, TraderAgentMetrics metrics) : DelegatingChatClient(model)
{
    private readonly BetaFallbackState modelThatAnswersTheQuestion = BetaFallbackState.Create();

    public override Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        GetStreamingResponseAsync(messages, options, cancellationToken).ToChatResponseAsync(cancellationToken);

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (await turn.Budget.RefusalOfTheNextModelCallAsync() is { } refusal)
        {
            throw new ModelCallRefusedException(refusal);
        }

        var usage = new UsageDetails();
        var hasAnswered = false;
        var hasFinished = false;
        var failedBeforeAnswering = false;
        await using var updates = base.GetStreamingResponseAsync(messages, options, cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                try
                {
                    using (modelThatAnswersTheQuestion.Use())
                    {
                        if (!await updates.MoveNextAsync())
                        {
                            break;
                        }
                    }
                }
                catch (Exception exception) when (!hasAnswered && exception is not OperationCanceledException)
                {
                    failedBeforeAnswering = true;
                    throw;
                }

                hasAnswered = true;
                hasFinished |= updates.Current.FinishReason is not null;
                foreach (var reported in updates.Current.Contents.OfType<UsageContent>())
                {
                    usage.Add(reported.Details);
                }

                yield return updates.Current;
            }
        }
        finally
        {
            if (!failedBeforeAnswering)
            {
                await ChargeAsync(usage, hasFinished ? 0 : mostOutputTokens);
            }
        }
    }

    private async Task ChargeAsync(UsageDetails usage, long unreportedOutput)
    {
        metrics.Count(turn.Trader.Id, modelName, usage);
        metrics.CountUnreported(turn.Trader.Id, modelName, unreportedOutput);
        await turn.Budget.SpendAsync((usage.InputTokenCount ?? 0) + (usage.OutputTokenCount ?? 0) + unreportedOutput);
    }
}
