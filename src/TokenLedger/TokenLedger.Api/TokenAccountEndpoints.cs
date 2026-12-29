using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TokenLedger.UseCases;

namespace TokenLedger.Api;

public static class TokenAccountEndpoints
{
    public static IEndpointRouteBuilder MapTokenAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/accounts").WithTags("Accounts")
            .MapGet("/{accountId}", GetAccountAsync)
            .WithName("getTokenAccount")
            .WithSummary("Get the tokens an account holds and the dollars it deposited that wait for their tokens, and the tokens it pledged.")
            .RequireScope(TokenLedgerApiScopes.Read);
        endpoints.MapGroup("/accounts").WithTags("Accounts")
            .MapGet("/{accountId}/movements", ListMovementsAsync)
            .WithName("listTokenMovements")
            .WithSummary($"List the latest movements of an account, newest first, at most {BrowseTokenLedger.MostMovements}.")
            .RequireScope(TokenLedgerApiScopes.Read);
        endpoints.MapGroup("/reserve").WithTags("Reserve")
            .MapGet("/", AuditReserveAsync)
            .WithName("auditReserve")
            .WithSummary("Compare the dollars of the reserve with the tokens in circulation, the accounts and the movements. A gap stops the issuance.")
            .RequireScope(TokenLedgerApiScopes.Read);
        endpoints.MapGroup("/issuance-requests").WithTags("Movements")
            .MapGet("/", ListIssuanceRequestsAsync)
            .WithName("listIssuanceRequests")
            .WithSummary("List the issuances that await the approval of a second person, oldest first. A request is forgotten after a day.")
            .RequireScope(TokenLedgerApiScopes.Read);
        return endpoints;
    }

    private static async Task<Ok<IReadOnlyList<IssuanceRequestResponse>>> ListIssuanceRequestsAsync(BrowseIssuanceRequests requests, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        TypedResults.Ok((IReadOnlyList<IssuanceRequestResponse>)[.. (await requests.ListOpenAsync(cancellationToken)).Select(request => IssuanceRequestResponse.Of(request, LedgerTexts.PersonOf(user)))]);

    private static async Task<Results<Ok<TokenAccountResponse>, NotFound>> GetAccountAsync(string accountId, BrowseTokenLedger ledger, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        await ledger.FindAccountAsync(accountId, cancellationToken) is { } account
            ? TypedResults.Ok(TokenAccountResponse.Of(account, LedgerTexts.PersonOf(user)))
            : TypedResults.NotFound();

    private static async Task<Ok<IReadOnlyList<TokenMovementResponse>>> ListMovementsAsync(string accountId, BrowseTokenLedger ledger, CancellationToken cancellationToken, int count = 50)
    {
        var movements = await ledger.ListMovementsAsync(accountId, count, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<TokenMovementResponse>)[.. movements.Select(TokenMovementResponse.Of)]);
    }

    private static async Task<Ok<ReserveAuditResponse>> AuditReserveAsync(BrowseTokenLedger ledger, CancellationToken cancellationToken) =>
        TypedResults.Ok(ReserveAuditResponse.Of(await ledger.AuditAsync(cancellationToken)));
}
