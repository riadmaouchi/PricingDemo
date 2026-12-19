using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using PricingParameters.Adapters;
using PricingParameters.Contracts;
using PricingParameters.Entities;
using PricingParameters.UseCases;

namespace PricingParameters.Api;

public static class UnderlyingPricingParametersEndpoints
{
    public static IEndpointRouteBuilder MapUnderlyingPricingParametersEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var parameters = endpoints.MapGroup("/underlying-pricing-parameters").WithTags("Underlying pricing parameters");
        parameters.MapGet("/", ListUnderlyingPricingParametersAsync)
            .WithName("listUnderlyingPricingParameters")
            .WithSummary("List the pricing parameters of every underlying.")
            .RequireScope(PricingParametersApiScopes.Read);
        parameters.MapGet("/{underlyingSymbol}", GetUnderlyingPricingParametersAsync)
            .WithName("getUnderlyingPricingParameters")
            .WithSummary("Get the current pricing parameters of one underlying.")
            .RequireScope(PricingParametersApiScopes.Read);
        parameters.MapPut("/{underlyingSymbol}", SetUnderlyingPricingParametersAsync)
            .WithName("setUnderlyingPricingParameters")
            .WithSummary("Define the parameters of an underlying, or revise them when the expected version matches.")
            .RequireScope(PricingParametersApiScopes.Write);
        parameters.MapPut("/{underlyingSymbol}/expiries/{expiryDate}", HoldExpiryAsync)
            .WithName("holdExpiryPricingParameters")
            .WithSummary("Force the volatility, the carry (rate and dividend) or both for one expiry of an underlying; sending none of them releases the expiry back to the underlying parameters.")
            .RequireScope(PricingParametersApiScopes.Write);
        parameters.MapGet("/{underlyingSymbol}/revisions", ListRevisionsAsync)
            .WithName("listUnderlyingPricingParametersRevisions")
            .WithSummary("List the latest revisions of the parameters of one underlying, newest first, with who changed them and what they force.")
            .RequireScope(PricingParametersApiScopes.Read);
        parameters.MapPost("/calibrations", CalibrateFromMarketAsync)
            .WithName("calibrateUnderlyingPricingParameters")
            .WithSummary("Calibrate volatility from the Deribit DVOL index (30-day realized volatility when no index exists) and the risk-free rate from the FRED 3-month Treasury bill.")
            .RequireScope(PricingParametersApiScopes.Write);
        return endpoints;
    }

    private static async Task<Ok<IReadOnlyList<CalibrationOutcomeResponse>>> CalibrateFromMarketAsync(
        CalibrateUnderlyingPricingParametersRequest request,
        CalibrateUnderlyingPricingParameters calibrate,
        CancellationToken cancellationToken)
    {
        var outcomes = await calibrate.ExecuteAsync([.. request.UnderlyingSymbols], cancellationToken);
        return TypedResults.Ok((IReadOnlyList<CalibrationOutcomeResponse>)
        [
            .. outcomes.Select(outcome => new CalibrationOutcomeResponse(
                outcome.UnderlyingSymbol,
                outcome.Change?.Parameters is not null,
                outcome.IsForcedByTheDesk ? "ForcedByTheDesk" : outcome.Change?.Rejection?.ToString(),
                outcome.MissingMarketData)),
        ]);
    }

    private static async Task<Ok<IReadOnlyList<PricingParametersRevisionDescription>>> ListRevisionsAsync(
        string underlyingSymbol,
        BrowseUnderlyingPricingParameters browse,
        CancellationToken cancellationToken,
        int count = 20)
    {
        var revisions = await browse.ListRevisionsAsync(underlyingSymbol, count, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<PricingParametersRevisionDescription>)[.. revisions.Select(revision => revision.ToDescription())]);
    }

    private static async Task<Ok<IReadOnlyList<UnderlyingPricingParametersDescription>>> ListUnderlyingPricingParametersAsync(
        BrowseUnderlyingPricingParameters browse,
        CancellationToken cancellationToken)
    {
        var all = await browse.ListAllAsync(cancellationToken);
        return TypedResults.Ok((IReadOnlyList<UnderlyingPricingParametersDescription>)[.. all.Select(parameters => parameters.ToDescription())]);
    }

    private static async Task<Results<Ok<UnderlyingPricingParametersDescription>, NotFound>> GetUnderlyingPricingParametersAsync(
        string underlyingSymbol,
        BrowseUnderlyingPricingParameters browse,
        CancellationToken cancellationToken) =>
        await browse.FindAsync(underlyingSymbol, cancellationToken) is { } parameters
            ? TypedResults.Ok(parameters.ToDescription())
            : TypedResults.NotFound();

    private static async Task<Results<Ok<UnderlyingPricingParametersDescription>, Conflict, ValidationProblem>> SetUnderlyingPricingParametersAsync(
        string underlyingSymbol,
        SetUnderlyingPricingParametersRequest request,
        SetUnderlyingPricingParameters setParameters,
        PricingParametersChangeMetrics metrics,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var result = await setParameters.ExecuteAsync(
            new SetUnderlyingPricingParametersCommand(
                underlyingSymbol,
                request.Volatility,
                request.RiskFreeRate,
                request.DividendYield,
                request.ExpectedVersion,
                new PricingParametersHold(request.ForcesVolatility, request.ForcesCarry),
                PricingParametersAuthor.TraderNamed(user.FindFirst("preferred_username")?.Value ?? user.FindFirst("azp")?.Value ?? user.FindFirst("sub")?.Value ?? ""),
                request.Reason),
            cancellationToken);
        if (result.Parameters is { Origin: PricingParametersOrigin.Trader } changed)
        {
            metrics.RecordTraderChange(changed.UnderlyingSymbol, changed.ChangedBy, changed.WasLargeChange, changed.ChangeReason);
        }

        return result switch
        {
            { Parameters: { } parameters } => TypedResults.Ok(parameters.ToDescription()),
            { Rejection: PricingParametersRejection.VersionConflict } => TypedResults.Conflict(),
            { Rejection: { } rejection } => TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["parameters"] = [rejection.ToString()] }),
            _ => throw new InvalidOperationException("Pricing parameters change produced neither parameters nor rejection."),
        };
    }

    private static async Task<Results<Ok<UnderlyingPricingParametersDescription>, Conflict, ValidationProblem>> HoldExpiryAsync(
        string underlyingSymbol,
        DateOnly expiryDate,
        HoldExpiryPricingParametersRequest request,
        HoldExpiryPricingParameters holdExpiry,
        PricingParametersChangeMetrics metrics,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var result = await holdExpiry.ExecuteAsync(
            new HoldExpiryPricingParametersCommand(
                underlyingSymbol,
                expiryDate,
                request.Volatility,
                request.RiskFreeRate,
                request.DividendYield,
                request.ExpectedVersion,
                PricingParametersAuthor.TraderNamed(user.FindFirst("preferred_username")?.Value ?? user.FindFirst("azp")?.Value ?? user.FindFirst("sub")?.Value ?? ""),
                request.Reason),
            cancellationToken);
        if (result.Parameters is { Origin: PricingParametersOrigin.Trader } changed)
        {
            metrics.RecordTraderChange(changed.UnderlyingSymbol, changed.ChangedBy, changed.WasLargeChange, changed.ChangeReason);
        }

        return result switch
        {
            { Parameters: { } parameters } => TypedResults.Ok(parameters.ToDescription()),
            { Rejection: PricingParametersRejection.VersionConflict } => TypedResults.Conflict(),
            { Rejection: { } rejection } => TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["parameters"] = [rejection.ToString()] }),
            _ => throw new InvalidOperationException("Expiry hold produced neither parameters nor rejection."),
        };
    }
}
