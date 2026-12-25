using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester;

public static class QuotingRulesComparisonEndpoints
{
    public const int MostSettings = 4;
    public const int LongestReactionInMilliseconds = 10_000;

    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(1);

    public static IEndpointRouteBuilder MapQuotingRulesComparisonEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/quoting-rules-comparisons").WithTags("Quoting backtests")
            .MapPost("/", CompareAsync)
            .WithName("compareQuotingRules")
            .WithSummary("Replay the traded requests of a recorded period of at most a day under up to four sets of automatic pricing rules, with the code of the live request, and compare what each would have traded and earned. Requests that ended without a trade say no price and are only counted. Nothing is traded and nothing is kept.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireScope(BacktesterScopes.Run);
        return endpoints;
    }

    private static async Task<Results<Ok<QuotingRulesComparisonResponse>, ValidationProblem, ProblemHttpResult>> CompareAsync(
        QuotingRulesComparisonRequest request,
        CompareQuotingRules compareQuotingRules,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var refusals = RefusalsOf(request, clock.GetUtcNow());
        if (refusals.Count > 0)
        {
            return TypedResults.ValidationProblem(refusals);
        }

        var underlyingSymbol = request.UnderlyingSymbol!.Trim().ToUpperInvariant();
        var comparison = await compareQuotingRules.RunAsync(
            new QuotingRulesToCompare(
                underlyingSymbol,
                request.From,
                request.Before,
                TimeSpan.FromMilliseconds(request.ClientReactionMilliseconds),
                TiersOf(request),
                [.. request.Settings!.Select(setting => setting!.ToRules())]),
            cancellationToken);
        return comparison switch
        {
            null => TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The recorded requests or their market do not answer"),
            { IsTooLongToReplay: true } => TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["before"] = [$"The requests of this period need {comparison.MarketToReplay.TotalHours:0.#} hours of market; at most {CompareQuotingRules.LongestReplay.TotalHours:0} are replayed at once."],
            }),
            _ => TypedResults.Ok(QuotingRulesComparisonResponse.Of(underlyingSymbol, comparison)),
        };
    }

    private static ClientTiers TiersOf(QuotingRulesComparisonRequest request) =>
        request.ClientTiers is { } tiers ? new ClientTiers(tiers) : ClientTiers.None;

    private static Dictionary<string, string[]> RefusalsOf(QuotingRulesComparisonRequest request, DateTimeOffset now)
    {
        var refusals = RefusalsOfRules(request.UnderlyingSymbol, request.ClientReactionMilliseconds, TiersOf(request), request.Settings);
        if (request.Before <= request.From || request.Before - request.From > LongestPeriod)
        {
            refusals["before"] = ["The period lasts at most a day and ends after it starts."];
        }
        else if (request.Before > now)
        {
            refusals["before"] = ["The period is over."];
        }

        return refusals;
    }

    internal static Dictionary<string, string[]> RefusalsOfRules(string? underlyingSymbol, int clientReactionMilliseconds, ClientTiers tiers, IReadOnlyList<QuotingRulesSettingRequest?>? settings)
    {
        var refusals = new Dictionary<string, string[]>();
        RefuseWhen(string.IsNullOrWhiteSpace(underlyingSymbol), "underlyingSymbol", "An underlying is required.");
        RefuseWhen(clientReactionMilliseconds is < 0 or > LongestReactionInMilliseconds, "clientReactionMilliseconds", $"clientReactionMilliseconds is between 0 and {LongestReactionInMilliseconds}.");
        RefuseWhen(!tiers.IsValid, "clientTiers", "Each client has a tier with a name.");
        RefuseWhen(settings is not { Count: >= 1 and <= MostSettings }, "settings", $"Between 1 and {MostSettings} settings are compared.");
        RefuseWhen(settings?.Any(setting => !AreRules(setting)) == true, "settings", "Each setting has at least one rule, within the limits of the automatic pricing rules of the desk.");
        return refusals;

        void RefuseWhen(bool isRefused, string field, string reason)
        {
            if (isRefused)
            {
                refusals.TryAdd(field, [reason]);
            }
        }
    }

    private static bool AreRules(QuotingRulesSettingRequest? setting) =>
        setting?.Rules is { Count: > 0 } rules && !rules.Contains(null) && setting.ToRules().IsValid;
}
