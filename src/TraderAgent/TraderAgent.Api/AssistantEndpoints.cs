using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TraderAgent.Adapters;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Api;

public static class AssistantEndpoints
{
    public const string TextEvent = "text";
    public const string ReadingEvent = "reading";
    public const string EndedEvent = "ended";

    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var assistant = endpoints.MapGroup("/assistant").WithTags("Desk assistant");
        assistant.MapGet("/", DescribeAsync)
            .WithName("describeAssistant")
            .WithSummary("Tell whether the desk assistant is on and what the signed-in trader spent of the tokens of the day.")
            .RequireScope(TraderAgentApiScopes.Ask);
        assistant.MapPost("/questions", Ask)
            .WithName("askAssistant")
            .WithSummary("Ask the desk assistant a question; the answer is streamed as server-sent events: the readings it makes, its text, then how it ended.")
            .Produces<AnswerEventResponse>(StatusCodes.Status200OK, "text/event-stream")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireScope(TraderAgentApiScopes.Ask);
        return endpoints;
    }

    private static async Task<Results<Ok<AssistantStatusResponse>, ForbidHttpResult>> DescribeAsync(ClaimsPrincipal user, AnswerTrader answering, TraderAgentOptions options) =>
        TraderOf(user) is { } trader
            ? TypedResults.Ok(new AssistantStatusResponse(options.Enabled, options.Enabled ? await answering.TokensSpentTodayAsync(trader.Id) : 0, options.DailyTokensPerTrader))
            : TypedResults.Forbid();

    private static Results<ServerSentEventsResult<AnswerEventResponse>, ValidationProblem, ForbidHttpResult, ProblemHttpResult> Ask(
        QuestionRequest request,
        ClaimsPrincipal user,
        AnswerTrader answering,
        TraderAgentOptions options,
        CancellationToken cancellationToken)
    {
        if (TraderOf(user) is not { } trader)
        {
            return TypedResults.Forbid();
        }

        if (!options.Enabled)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The desk assistant is off");
        }

        if (TraderQuestion.From(request.Text) is not { } question)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["text"] = [$"A question has 1 to {TraderQuestion.MostCharacters} characters."],
            });
        }

        return TypedResults.ServerSentEvents(EventsOf(answering.AskAsync(trader, question, cancellationToken), cancellationToken));
    }

    private static async IAsyncEnumerable<SseItem<AnswerEventResponse>> EventsOf(IAsyncEnumerable<AnswerStep> steps, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var step in steps.WithCancellation(cancellationToken))
        {
            switch (step)
            {
                case AnswerText written:
                    yield return new SseItem<AnswerEventResponse>(new AnswerEventResponse(Text: written.Text), TextEvent);
                    break;
                case DeskRead read:
                    yield return new SseItem<AnswerEventResponse>(new AnswerEventResponse(Reading: read.Reading), ReadingEvent);
                    break;
                case AnswerEnded ended:
                    yield return new SseItem<AnswerEventResponse>(new AnswerEventResponse(Ending: ended.Ending.ToString(), TokensSpentToday: ended.TokensSpentToday), EndedEvent);
                    break;
            }
        }
    }

    internal static AssistedTrader? TraderOf(ClaimsPrincipal user) =>
        user.FindFirst("sub")?.Value is { Length: > 0 } trader
            ? new AssistedTrader(trader, user.FindFirst("preferred_username")?.Value is { Length: > 0 } name ? name : trader)
            : null;
}
