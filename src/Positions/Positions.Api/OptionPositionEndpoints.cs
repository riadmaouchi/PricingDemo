using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using Positions.Entities;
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
        endpoints.MapGroup("/positions").WithTags("Positions")
            .MapGet("/result", MeasureResultAsync)
            .WithName("measureDeskResult")
            .WithSummary("Tell, per underlying, what the options of the desk earned over a period of at most 31 days: their value at its end less their value at its start and the premiums paid, at the recorded mids of the venues; an option without a recorded price is counted, never priced at zero.")
            .RequireScope(PositionsApiScopes.Read);
        return endpoints;
    }

    private static async Task<Results<Ok<IReadOnlyList<UnderlyingResultResponse>>, ValidationProblem>> MeasureResultAsync(
        MeasureDeskResult measure,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        if (!UnderlyingResult.IsPeriod(from, to))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["to"] = [$"to must follow from by at most {UnderlyingResult.LongestPeriod.TotalDays} days."],
            });
        }

        var results = await measure.MeasureAsync(from, to, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<UnderlyingResultResponse>)[.. results.Select(UnderlyingResultResponse.Of)]);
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
