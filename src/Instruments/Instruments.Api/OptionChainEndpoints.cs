using HttpApiConventions;
using Instruments.Contracts;
using Instruments.Entities;
using Instruments.UseCases;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Instruments.Api;

public static class OptionChainEndpoints
{
    private const int DefaultUnderlyingSuggestions = 20;

    public static IEndpointRouteBuilder MapOptionChainEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var chains = endpoints.MapGroup("/option-chains").WithTags("Option chains");
        chains.MapPost("/", ListOptionChainAsync)
            .WithName("listOptionChain")
            .WithSummary("List a new option chain with a call and a put for every strike.")
            .RequireScope(InstrumentsApiScopes.Write);
        chains.MapPost("/reconciliations", ReconcileVenueOptionChainsAsync)
            .WithName("reconcileVenueOptionChains")
            .WithSummary("Reconcile listed chains with every enabled venue: list new chains and strikes, revise tick sizes, delist what venues no longer trade.")
            .RequireScope(InstrumentsApiScopes.Import);
        chains.MapGet("/{underlyingSymbol}/{expiryDate}", GetOptionChainAsync)
            .WithName("getOptionChain")
            .WithSummary("Get every contract of the chain of an underlying for one expiry date.")
            .RequireScope(InstrumentsApiScopes.Read);
        endpoints.MapGet("/underlyings", ListUnderlyingSymbolsAsync)
            .WithTags("Option chains")
            .WithName("listUnderlyings")
            .WithSummary("List, in alphabetical order, the underlyings that have at least one listed option chain and whose symbol starts with the given prefix.")
            .RequireScope(InstrumentsApiScopes.Read);
        endpoints.MapGet("/underlyings/{underlyingSymbol}/expiries", ListExpiriesAsync)
            .WithTags("Option chains")
            .WithName("listUnderlyingExpiries")
            .WithSummary("List the expiry dates for which the underlying has a listed chain.")
            .RequireScope(InstrumentsApiScopes.Read);
        return endpoints;
    }

    private static async Task<Results<Created<IReadOnlyList<OptionContractDescription>>, Conflict<ProblemDetailsResponse>, ValidationProblem>> ListOptionChainAsync(
        ListOptionChainRequest request,
        ListOptionChain listOptionChain,
        CancellationToken cancellationToken)
    {
        var listing = await listOptionChain.ExecuteAsync(
            new ListOptionChainCommand(request.UnderlyingSymbol, request.ExpiryDate, request.Strikes),
            cancellationToken);
        return listing.Rejection switch
        {
            null => TypedResults.Created(
                $"/v1/option-chains/{listing.Contracts[0].UnderlyingSymbol}/{request.ExpiryDate:yyyy-MM-dd}",
                (IReadOnlyList<OptionContractDescription>)[.. listing.Contracts.Select(contract => contract.ToDescription())]),
            OptionContractRejection.ChainAlreadyListed => TypedResults.Conflict(new ProblemDetailsResponse("Option chain already listed", listing.Rejection.Value.ToString())),
            { } rejection => TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["chain"] = [rejection.ToString()] }),
        };
    }

    private static async Task<Ok<OptionChainReconciliationSummary>> ReconcileVenueOptionChainsAsync(ReconcileOptionChains reconcileOptionChains, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reconcileOptionChains.ExecuteAsync(cancellationToken));

    private static async Task<Ok<IReadOnlyList<OptionContractDescription>>> GetOptionChainAsync(
        string underlyingSymbol,
        DateOnly expiryDate,
        BrowseOptionContracts browseOptionContracts,
        CancellationToken cancellationToken)
    {
        var contracts = await browseOptionContracts.ListChainAsync(new OptionChainKey(underlyingSymbol, expiryDate), cancellationToken);
        return TypedResults.Ok((IReadOnlyList<OptionContractDescription>)[.. contracts.Select(contract => contract.ToDescription())]);
    }

    private static async Task<Ok<IReadOnlyList<string>>> ListUnderlyingSymbolsAsync(
        BrowseOptionContracts browseOptionContracts,
        CancellationToken cancellationToken,
        string? startingWith = null,
        int limit = DefaultUnderlyingSuggestions) =>
        TypedResults.Ok(await browseOptionContracts.ListUnderlyingSymbolsAsync(startingWith, limit, cancellationToken));

    private static async Task<Ok<IReadOnlyList<DateOnly>>> ListExpiriesAsync(
        string underlyingSymbol,
        BrowseOptionContracts browseOptionContracts,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await browseOptionContracts.ListExpiriesAsync(underlyingSymbol, cancellationToken));
}
