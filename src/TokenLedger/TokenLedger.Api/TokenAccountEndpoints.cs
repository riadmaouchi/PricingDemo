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
        return endpoints;
    }

    private static async Task<Results<Ok<TokenAccountResponse>, NotFound>> GetAccountAsync(string accountId, BrowseTokenLedger ledger, CancellationToken cancellationToken) =>
        await ledger.FindAccountAsync(accountId, cancellationToken) is { } account
            ? TypedResults.Ok(new TokenAccountResponse(account.AccountId, account.Balance, account.DollarsAwaitingIssuance, account.Pledged))
            : TypedResults.NotFound();

    private static async Task<Ok<IReadOnlyList<TokenMovementResponse>>> ListMovementsAsync(string accountId, BrowseTokenLedger ledger, CancellationToken cancellationToken, int count = 50)
    {
        var movements = await ledger.ListMovementsAsync(accountId, count, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<TokenMovementResponse>)[.. movements.Select(TokenMovementResponse.Of)]);
    }

    private static async Task<Ok<ReserveAuditResponse>> AuditReserveAsync(BrowseTokenLedger ledger, CancellationToken cancellationToken) =>
        TypedResults.Ok(ReserveAuditResponse.Of(await ledger.AuditAsync(cancellationToken)));
}
