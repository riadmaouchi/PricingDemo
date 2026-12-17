using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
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
