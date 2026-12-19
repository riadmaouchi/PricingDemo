using System.Globalization;
using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Api;

public static class ArchivedRequestEndpoints
{
    public static IEndpointRouteBuilder MapArchivedRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/requests").WithTags("Request history")
            .MapGet("/", BrowseAsync)
            .WithName("browseSettledRequests")
            .WithSummary("Browse the settled requests for stream, newest first, by client, underlying and settlement time.")
            .RequireScope(RequestHistoryApiScopes.Read);
        endpoints.MapGroup("/requests").WithTags("Request history")
            .MapGet("/mine", BrowseOwnAsync)
            .WithName("browseOwnSettledRequests")
            .WithSummary("Browse the settled requests for stream of the signed-in client, newest first: outcome and trade, without the decisions of the desk.")
            .RequireScope(RequestHistoryApiScopes.ReadOwn);
        endpoints.MapGroup("/requests").WithTags("Request history")
            .MapGet("/decisions", ExportDecisions)
            .WithName("exportDecisionAudit")
            .WithSummary("Export as CSV every decision of the requests settled in a period of at most 31 days, oldest first, with one settlement line per request.")
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .RequireScope(RequestHistoryApiScopes.Read);
        return endpoints;
    }

    private static async Task<Ok<IReadOnlyList<ArchivedRequestResponse>>> BrowseAsync(
        BrowseRequestHistory browse,
        CancellationToken cancellationToken,
        string? clientId = null,
        string? underlyingSymbol = null,
        DateTimeOffset? settledFrom = null,
        DateTimeOffset? settledBefore = null,
        int? limit = null)
    {
        var requests = await browse.BrowseAsync(RequestHistoryQuery.Of(clientId, underlyingSymbol, settledFrom, settledBefore, limit), cancellationToken);
        return TypedResults.Ok((IReadOnlyList<ArchivedRequestResponse>)[.. requests.Select(ArchivedRequestResponse.Of)]);
    }

    private static Results<PushStreamHttpResult, ValidationProblem> ExportDecisions(HttpContext context, ExportDecisionAudit export, DateTimeOffset settledFrom, DateTimeOffset settledBefore)
    {
        if (!DecisionAudit.IsPeriod(settledFrom, settledBefore))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["settledBefore"] = [$"settledBefore must follow settledFrom by at most {DecisionAudit.LongestPeriod.TotalDays} days."],
            });
        }

        return TypedResults.Stream(
            async body =>
            {
                await using var writer = new StreamWriter(body, leaveOpen: true);
                await foreach (var line in export.LinesAsync(settledFrom, settledBefore, context.RequestAborted))
                {
                    await writer.WriteLineAsync(line.AsMemory(), context.RequestAborted);
                }
            },
            "text/csv",
            string.Create(CultureInfo.InvariantCulture, $"decisions-{settledFrom:yyyyMMdd}-{settledBefore:yyyyMMdd}.csv"));
    }

    private static async Task<Results<Ok<IReadOnlyList<OwnRequestResponse>>, ForbidHttpResult>> BrowseOwnAsync(
        ClaimsPrincipal user,
        BrowseRequestHistory browse,
        CancellationToken cancellationToken,
        string? underlyingSymbol = null,
        int? limit = null)
    {
        if (user.FindFirst("sub")?.Value is not { Length: > 0 } clientId)
        {
            return TypedResults.Forbid();
        }

        var requests = await browse.BrowseAsync(RequestHistoryQuery.Of(clientId, underlyingSymbol, null, null, limit), cancellationToken);
        return TypedResults.Ok((IReadOnlyList<OwnRequestResponse>)[.. requests.Select(OwnRequestResponse.Of)]);
    }
}
