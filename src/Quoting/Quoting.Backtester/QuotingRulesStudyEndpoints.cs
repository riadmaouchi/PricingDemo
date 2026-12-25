using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester;

public static class QuotingRulesStudyEndpoints
{
    public const int MostDays = 14;

    public static IEndpointRouteBuilder MapQuotingRulesStudyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var studies = endpoints.MapGroup("/quoting-rules-studies").WithTags("Quoting backtests").RequireScope(BacktesterScopes.Run);
        studies.MapPost("/", AskAsync)
            .WithName("studyQuotingRules")
            .WithSummary("Ask for the traded requests of up to fourteen finished days to be replayed under up to four sets of automatic pricing rules. The days are replayed in the background, one trader having one unfinished study at a time, and the report is kept thirty days. Nothing is traded.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        studies.MapGet("/", LatestAsync)
            .WithName("listQuotingRulesStudies")
            .WithSummary("The latest studies the signed-in trader asked for, newest first, with the days replayed so far.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        studies.MapGet("/{studyId:guid}", ReadAsync)
            .WithName("readQuotingRulesStudy")
            .WithSummary("One study of the signed-in trader: each day replayed so far and their total.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static async Task<Results<Accepted<QuotingRulesStudyResponse>, ValidationProblem, ProblemHttpResult>> AskAsync(
        QuotingRulesStudyRequest request,
        ClaimsPrincipal user,
        [FromServices] TimeProvider clock,
        IServiceProvider services)
    {
        var refusals = RefusalsOf(request, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        if (refusals.Count > 0)
        {
            return TypedResults.ValidationProblem(refusals);
        }

        if (services.GetService<IQuotingRulesStudies>() is not { } studies)
        {
            return NotKept();
        }

        var trader = TraderOf(user);
        if ((await studies.UnfinishedAsync()).Any(unfinished => unfinished.Trader == trader))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "A study of this trader is not finished yet");
        }

        var study = new QuotingRulesStudy(
            Guid.CreateVersion7(clock.GetUtcNow()),
            trader,
            clock.GetUtcNow(),
            request.UnderlyingSymbol!.Trim().ToUpperInvariant(),
            request.FirstDay,
            request.LastDay,
            TimeSpan.FromMilliseconds(request.ClientReactionMilliseconds),
            TiersOf(request),
            [.. request.Settings!.Select(setting => setting!.ToRules())]);
        await studies.KeepAsync(study);
        return TypedResults.Accepted($"/v1/quoting-rules-studies/{study.Id}", QuotingRulesStudyResponse.Of(study, []));
    }

    private static async Task<Results<Ok<IReadOnlyList<QuotingRulesStudyResponse>>, ProblemHttpResult>> LatestAsync(ClaimsPrincipal user, IServiceProvider services)
    {
        if (services.GetService<IQuotingRulesStudies>() is not { } studies)
        {
            return NotKept();
        }

        var latest = new List<QuotingRulesStudyResponse>();
        foreach (var study in await studies.LatestOfAsync(TraderOf(user)))
        {
            latest.Add(QuotingRulesStudyResponse.Of(study, await studies.DaysOfAsync(study.Id)));
        }

        return TypedResults.Ok<IReadOnlyList<QuotingRulesStudyResponse>>(latest);
    }

    private static async Task<Results<Ok<QuotingRulesStudyResponse>, ProblemHttpResult>> ReadAsync(Guid studyId, ClaimsPrincipal user, IServiceProvider services)
    {
        if (services.GetService<IQuotingRulesStudies>() is not { } studies)
        {
            return NotKept();
        }

        return await studies.FindAsync(studyId) is { } study && study.Trader == TraderOf(user)
            ? TypedResults.Ok(QuotingRulesStudyResponse.Of(study, await studies.DaysOfAsync(studyId)))
            : TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such study");
    }

    private static ProblemHttpResult NotKept() =>
        TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Studies need the recorded requests and the desk state store");

    private static string TraderOf(ClaimsPrincipal user) => user.FindFirst("sub")?.Value ?? "";

    private static ClientTiers TiersOf(QuotingRulesStudyRequest request) =>
        request.ClientTiers is { } tiers ? new ClientTiers(tiers) : ClientTiers.None;

    private static Dictionary<string, string[]> RefusalsOf(QuotingRulesStudyRequest request, DateOnly today)
    {
        var refusals = QuotingRulesComparisonEndpoints.RefusalsOfRules(request.UnderlyingSymbol, request.ClientReactionMilliseconds, TiersOf(request), request.Settings);
        if (request.LastDay < request.FirstDay || request.LastDay.DayNumber - request.FirstDay.DayNumber >= MostDays)
        {
            refusals["lastDay"] = [$"A study lasts between 1 and {MostDays} days."];
        }
        else if (request.LastDay >= today)
        {
            refusals["lastDay"] = ["The last day is over (UTC)."];
        }

        return refusals;
    }
}
