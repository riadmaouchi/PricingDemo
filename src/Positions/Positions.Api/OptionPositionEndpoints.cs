using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using Positions.UseCases;

namespace Positions.Api;

public static class OptionPositionEndpoints
{
    public static IEndpointRouteBuilder MapOptionPositionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/positions").WithTags("Positions")
            .MapGet("/", ListPositionsAsync)
            .WithName("listPositions")
            .WithSummary("List the positions of the desk, for one underlying or all, with their average open price and realized profit and loss.")
            .RequireScope(PositionsApiScopes.Read);
        return endpoints;
    }

    private static async Task<Ok<IReadOnlyList<OptionPositionResponse>>> ListPositionsAsync(
        BrowsePositions browse,
        CancellationToken cancellationToken,
        string? underlyingSymbol = null)
    {
        var positions = await browse.ListAsync(underlyingSymbol, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<OptionPositionResponse>)[.. positions.Select(OptionPositionResponse.Of)]);
    }
}
