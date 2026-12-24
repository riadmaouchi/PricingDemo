using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester;

public static class HedgeComparisonEndpoints
{
    public const int MostSettings = 4;
    public const int LongestSliceInSeconds = 3_600;

    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(1);

    public static IEndpointRouteBuilder MapHedgeComparisonEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/hedge-comparisons").WithTags("Hedge backtests")
            .MapPost("/", CompareAsync)
            .WithName("compareHedges")
            .WithSummary("Replay one hedge on a recorded period of at most a day under up to four settings, with the rules of the live hedge order, and compare what each would have filled and paid. Nothing is traded and nothing is kept.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireScope(BacktesterScopes.Run);
        return endpoints;
    }

    private static async Task<Results<Ok<HedgeComparisonResponse>, ValidationProblem, ProblemHttpResult>> CompareAsync(
        HedgeComparisonRequest request,
        CompareHedges compareHedges,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var refusals = RefusalsOf(request, clock.GetUtcNow());
        if (refusals.Count > 0)
        {
            return TypedResults.ValidationProblem(refusals);
        }

        var hedge = new HedgeToCompare(
            request.UnderlyingSymbol!.Trim().ToUpperInvariant(),
            Enum.Parse<HedgeSide>(request.Side!),
            request.Units,
            request.StartsAt,
            request.EndsAt,
            TimeSpan.FromSeconds(request.SliceSeconds),
            request.LimitPrice,
            [.. request.Settings!.Select(setting => new HedgeSetting(Enum.Parse<SlicingStrategy>(setting!.Strategy!), setting.ParticipationRate))]);
        return await compareHedges.RunAsync(hedge, cancellationToken) is { } comparison
            ? TypedResults.Ok(HedgeComparisonResponse.Of(hedge.UnderlyingSymbol, comparison))
            : TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The market history does not answer");
    }

    private static Dictionary<string, string[]> RefusalsOf(HedgeComparisonRequest request, DateTimeOffset now)
    {
        var refusals = new Dictionary<string, string[]>();
        RefuseWhen(string.IsNullOrWhiteSpace(request.UnderlyingSymbol), "underlyingSymbol", "An underlying is required.");
        RefuseWhen(!IsNameOf<HedgeSide>(request.Side), "side", "side is Buy or Sell.");
        RefuseWhen(request.Units <= 0m, "units", "units is above zero.");
        RefuseWhen(request.LimitPrice is <= 0m, "limitPrice", "limitPrice is above zero.");
        RefuseWhen(request.SliceSeconds is < 1 or > LongestSliceInSeconds, "sliceSeconds", $"sliceSeconds is between 1 and {LongestSliceInSeconds}.");
        RefuseWhen(request.EndsAt <= request.StartsAt || request.EndsAt - request.StartsAt > LongestPeriod, "endsAt", "The period lasts at most a day and ends after it starts.");
        RefuseWhen(request.EndsAt > now - HedgeOrder.ClosingWindow, "endsAt", "The period is over since a minute at least.");
        RefuseWhen(request.Settings is not { Count: >= 1 and <= MostSettings }, "settings", $"Between 1 and {MostSettings} settings are compared.");
        RefuseWhen(request.Settings?.Any(setting => !IsReplayed(setting?.Strategy)) == true, "settings", "strategy is Twap, Vwap or Pov.");
        return refusals;

        void RefuseWhen(bool isRefused, string field, string reason)
        {
            if (isRefused)
            {
                refusals.TryAdd(field, [reason]);
            }
        }
    }

    private static bool IsReplayed(string? strategy) => IsNameOf<SlicingStrategy>(strategy) && strategy != nameof(SlicingStrategy.Resting);

    private static bool IsNameOf<TNamed>(string? text)
        where TNamed : struct, Enum => Enum.GetNames<TNamed>().Contains(text);
}
