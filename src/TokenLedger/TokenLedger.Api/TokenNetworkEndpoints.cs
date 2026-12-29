using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TokenLedger.UseCases;

namespace TokenLedger.Api;

public sealed record TokenNetworkResponse(
    string Agreement,
    string? Network,
    string? Contract,
    decimal? TokensOfTheLedger,
    decimal? TokensOnTheNetwork,
    int? MovementsWaiting,
    IReadOnlyList<string> AccountsThatDiffer)
{
    public static TokenNetworkResponse Of(AuditedNetwork audited) => new(
        audited.Audit.Agreement.ToString(),
        audited.Network?.Name,
        audited.Network?.Contract,
        audited.Audit.TokensOfTheLedger,
        audited.Audit.TokensOnTheNetwork,
        audited.Audit.MovementsWaiting,
        audited.Audit.AccountsThatDiffer);
}

public static class TokenNetworkEndpoints
{
    public static IEndpointRouteBuilder MapTokenNetworkEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/reserve").WithTags("Reserve")
            .MapGet("/network", AuditNetworkAsync)
            .WithName("auditTokenNetwork")
            .WithSummary("Compare the ledger with its copy on the test network, account by account. Answers 404 when the ledger has no network.")
            .RequireScope(TokenLedgerApiScopes.Read);
        return endpoints;
    }

    private static async Task<Results<Ok<TokenNetworkResponse>, NotFound>> AuditNetworkAsync(AuditTheNetwork audit, CancellationToken cancellationToken) =>
        await audit.AuditAsync(cancellationToken) is { } audited ? TypedResults.Ok(TokenNetworkResponse.Of(audited)) : TypedResults.NotFound();
}
