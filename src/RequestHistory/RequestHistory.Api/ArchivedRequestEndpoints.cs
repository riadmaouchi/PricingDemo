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
            .WithSummary("Browse the settled requests for stream of the signed-in client, newest first: outcome and trade, without the decisions of the desk; the screen mid at the trade only where the gateway says the venues' screen may be shown.")
            .RequireScope(RequestHistoryApiScopes.ReadOwn);
        endpoints.MapGroup("/requests").WithTags("Request history")
            .MapGet("/decisions", ExportDecisions)
            .WithName("exportDecisionAudit")
            .WithSummary("Export as CSV every decision of the requests settled in a period of at most 31 days, oldest first, with one settlement line per request.")
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .RequireScope(RequestHistoryApiScopes.Read);
        endpoints.MapGroup("/requests").WithTags("Request history")
            .MapGet("/mark-outs", SummarizeMarkOutsAsync)
            .WithName("summarizeClientMarkOuts")
            .WithSummary("Sum, per client and horizon, the desk mark-out of the trades settled in a period of at most 31 days: positive when the market moved the desk's way.")
            .RequireScope(RequestHistoryApiScopes.Read);
        endpoints.MapGroup("/requests").WithTags("Request history")
            .MapGet("/client-profits", SummarizeProfitsAsync)
            .WithName("summarizeClientProfits")
            .WithSummary("Sum, per client, what the desk earned on the trades settled in a period of at most 31 days: margin against the screen mid at the trade, market move over the next minute and dollar delta left to hedge.")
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

    private static async Task<Results<Ok<IReadOnlyList<ClientMarkOutResponse>>, ValidationProblem>> SummarizeMarkOutsAsync(
        SummarizeClientMarkOuts summarize,
        DateTimeOffset settledFrom,
        DateTimeOffset settledBefore,
        CancellationToken cancellationToken)
    {
        if (settledBefore <= settledFrom || settledBefore - settledFrom > ClientMarkOuts.LongestPeriod)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["settledBefore"] = [$"settledBefore must follow settledFrom by at most {ClientMarkOuts.LongestPeriod.TotalDays} days."],
            });
        }

        var markOuts = await summarize.SummarizeAsync(settledFrom, settledBefore, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<ClientMarkOutResponse>)[.. markOuts.Select(ClientMarkOutResponse.Of)]);
    }

    private static async Task<Results<Ok<IReadOnlyList<ClientProfitResponse>>, ValidationProblem>> SummarizeProfitsAsync(
        SummarizeClientProfits summarize,
        DateTimeOffset settledFrom,
        DateTimeOffset settledBefore,
        CancellationToken cancellationToken)
    {
        if (settledBefore <= settledFrom || settledBefore - settledFrom > ClientProfits.LongestPeriod)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["settledBefore"] = [$"settledBefore must follow settledFrom by at most {ClientProfits.LongestPeriod.TotalDays} days."],
            });
        }

        var profits = await summarize.SummarizeAsync(settledFrom, settledBefore, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<ClientProfitResponse>)[.. profits.Select(ClientProfitResponse.Of)]);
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
        HttpRequest request,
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
        var showsVenueQuotes = VenueQuotesLicence.IsShownTo(request);
        return TypedResults.Ok((IReadOnlyList<OwnRequestResponse>)[.. requests.Select(archived => OwnRequestResponse.Of(archived, showsVenueQuotes))]);
    }
}
