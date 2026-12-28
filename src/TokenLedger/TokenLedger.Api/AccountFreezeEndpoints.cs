using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api;

using FreezeAnswer = Results<NoContent, ValidationProblem, ProblemHttpResult>;

public sealed record AccountFreezeRequest(string? Reason);

public static class AccountFreezeEndpoints
{
    public static IEndpointRouteBuilder MapAccountFreezeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/account-freezes").WithTags("Freezes")
            .MapGet("/", ListAsync)
            .WithName("listFrozenAccounts")
            .WithSummary("List the frozen accounts, the longest frozen first.")
            .RequireScope(TokenLedgerApiScopes.Read);
        endpoints.MapGroup("/account-freezes").WithTags("Freezes")
            .MapPut("/{accountId}", FreezeAsync)
            .WithName("freezeAccount")
            .WithSummary("Freeze an account at once, even one never used: no token enters nor leaves it, and its trades and results wait.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireScope(TokenLedgerApiScopes.Move);
        endpoints.MapGroup("/account-freeze-lifts").WithTags("Freezes")
            .MapPut("/{accountId}", LiftAsync)
            .WithName("liftAccountFreeze")
            .WithSummary("Lift the freeze of an account. Refused to the person who froze it.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireScope(TokenLedgerApiScopes.Move);
        return endpoints;
    }

    private static async Task<Ok<IReadOnlyList<AccountFreezeResponse>>> ListAsync(FreezeAccounts freezes, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        TypedResults.Ok((IReadOnlyList<AccountFreezeResponse>)[.. (await freezes.ListAsync(cancellationToken)).Select(frozen => AccountFreezeResponse.Of(frozen, LedgerTexts.PersonOf(user)))]);

    private static Task<FreezeAnswer> FreezeAsync(string accountId, AccountFreezeRequest request, FreezeAccounts freezes, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AnswerAsync(accountId, request, () => freezes.FreezeAsync(accountId, request.Reason!, LedgerTexts.PersonOf(user), cancellationToken));

    private static Task<FreezeAnswer> LiftAsync(string accountId, AccountFreezeRequest request, FreezeAccounts freezes, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AnswerAsync(accountId, request, () => freezes.LiftAsync(accountId, request.Reason!, LedgerTexts.PersonOf(user), cancellationToken));

    private static async Task<FreezeAnswer> AnswerAsync(string accountId, AccountFreezeRequest request, Func<Task<FreezeRefusal?>> decide)
    {
        if (LedgerTexts.RefusalsOf([("accountId", accountId), ("reason", request.Reason)]) is { Count: > 0 } refusals)
        {
            return TypedResults.ValidationProblem(refusals);
        }

        return await decide() is { } refusal
            ? TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: refusal.ToString())
            : TypedResults.NoContent();
    }
}
