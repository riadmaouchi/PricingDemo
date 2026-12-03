using HttpApiConventions;
using Instruments.Contracts;
using Instruments.UseCases;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Instruments.Api;

public static class OptionContractEndpoints
{
    public const int DefaultPageSize = 100;

    public static IEndpointRouteBuilder MapOptionContractEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var contracts = endpoints.MapGroup("/option-contracts").WithTags("Option contracts");
        contracts.MapGet("/", ListOptionContractPageAsync)
            .WithName("listOptionContracts")
            .WithSummary("Browse option contracts ordered by symbol with keyset pagination.")
            .RequireScope(InstrumentsApiScopes.Read);
        contracts.MapGet("/{optionId:guid}", GetOptionContractAsync)
            .WithName("getOptionContract")
            .WithSummary("Get one option contract by its identifier.")
            .RequireScope(InstrumentsApiScopes.Read);
        return endpoints;
    }

    private static async Task<Ok<OptionChainPage>> ListOptionContractPageAsync(
        BrowseOptionContracts browseOptionContracts,
        CancellationToken cancellationToken,
        string? underlyingSymbol = null,
        string? afterSymbol = null,
        int pageSize = DefaultPageSize)
    {
        var page = await browseOptionContracts.ListPageAsync(underlyingSymbol, afterSymbol, pageSize, cancellationToken);
        var nextPageAfterSymbol = page.Count == Math.Clamp(pageSize, 1, BrowseOptionContracts.MaximumPageSize) ? page[^1].Symbol : null;
        return TypedResults.Ok(new OptionChainPage([.. page.Select(contract => contract.ToDescription())], nextPageAfterSymbol));
    }

    private static async Task<Results<Ok<OptionContractDescription>, NotFound>> GetOptionContractAsync(
        Guid optionId,
        BrowseOptionContracts browseOptionContracts,
        CancellationToken cancellationToken) =>
        await browseOptionContracts.FindByIdAsync(optionId, cancellationToken) is { } contract
            ? TypedResults.Ok(contract.ToDescription())
            : TypedResults.NotFound();
}
