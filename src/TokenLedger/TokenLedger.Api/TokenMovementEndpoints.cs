using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api;

using IssuanceAnswer = Results<Ok<TokenMovementResponse>, Accepted<IssuanceAwaitingApprovalResponse>, ValidationProblem, ProblemHttpResult>;
using MovementAnswer = Results<Ok<TokenMovementResponse>, ValidationProblem, ProblemHttpResult>;

public static class TokenMovementEndpoints
{
    public static IEndpointRouteBuilder MapTokenMovementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMovement("deposits", "recordDeposit", "Record dollars received for an account. They wait for their tokens and grow the reserve.", DepositAsync);
        endpoints.MapMovement("issuances", "issueTokens", "Issue tokens to an account, at most the dollars it deposited. Two people send the same issuance: the first asks for it (202), the second approves it (200). Refused while the reserve is out of balance.", IssueAsync);
        endpoints.MapMovement("transfers", "transferTokens", "Move tokens from one account to another.", TransferAsync);
        endpoints.MapMovement("redemptions", "redeemTokens", "Destroy tokens of an account and take as many dollars out of the reserve.", RedeemAsync);
        endpoints.MapMovement("pledges", "pledgeTokens", "Set tokens of an account aside as collateral for the options it sold.", PledgeAsync);
        endpoints.MapMovement("pledge-releases", "releasePledge", "Give pledged tokens back to their account, never those its margin still needs. Refused while that margin cannot be measured.", ReleasePledgeAsync);
        return endpoints;
    }

    private static void MapMovement(this IEndpointRouteBuilder endpoints, string kind, string name, string summary, Delegate record) =>
        endpoints.MapGroup($"/{kind}").WithTags("Movements")
            .MapPut("/{movementId:guid}", record)
            .WithName(name)
            .WithSummary($"{summary} Sent again under the same identifier, a movement is recorded once.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireScope(TokenLedgerApiScopes.Move);

    private static Task<MovementAnswer> DepositAsync(Guid movementId, AccountMovementRequest request, MoveTokens move, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AnswerAsync([("account", request.Account)], () => move.DepositAsync(movementId, request.Account!, request.Amount, LedgerTexts.RequesterOf(user), cancellationToken));

    private static async Task<IssuanceAnswer> IssueAsync(Guid movementId, AccountMovementRequest request, MoveTokens move, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (LedgerTexts.RefusalsOf([("account", request.Account)]) is { Count: > 0 } refusals)
        {
            return TypedResults.ValidationProblem(refusals);
        }

        return await move.IssueAsync(movementId, request.Account!, request.Amount, LedgerTexts.PersonOf(user), cancellationToken) switch
        {
            { AwaitsApproval: true } => TypedResults.Accepted((string?)null, new IssuanceAwaitingApprovalResponse(movementId, request.Account!, request.Amount)),
            { Recorded: { } movement } => TypedResults.Ok(TokenMovementResponse.Of(movement)),
            { Refusal: MovementRefusal.InvalidAmount } => InvalidAmount(),
            { Refusal: var refusal } => RefusedFor(refusal),
        };
    }

    private static Task<MovementAnswer> RedeemAsync(Guid movementId, AccountMovementRequest request, MoveTokens move, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AnswerAsync([("account", request.Account)], () => move.RedeemAsync(movementId, request.Account!, request.Amount, LedgerTexts.RequesterOf(user), cancellationToken));

    private static Task<MovementAnswer> PledgeAsync(Guid movementId, AccountMovementRequest request, MoveTokens move, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AnswerAsync([("account", request.Account)], () => move.PledgeAsync(movementId, request.Account!, request.Amount, LedgerTexts.RequesterOf(user), cancellationToken));

    private static Task<MovementAnswer> ReleasePledgeAsync(Guid movementId, AccountMovementRequest request, MoveTokens move, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AnswerAsync([("account", request.Account)], () => move.ReleasePledgeAsync(movementId, request.Account!, request.Amount, LedgerTexts.RequesterOf(user), cancellationToken));

    private static Task<MovementAnswer> TransferAsync(Guid movementId, TransferRequest request, MoveTokens move, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AnswerAsync(
            [("fromAccount", request.FromAccount), ("toAccount", request.ToAccount), ("reference", request.Reference ?? "none")],
            () => move.TransferAsync(movementId, request.FromAccount!, request.ToAccount!, request.Amount, LedgerTexts.RequesterOf(user), request.Reference, cancellationToken));

    private static async Task<MovementAnswer> AnswerAsync(IEnumerable<(string Field, string? Text)> texts, Func<Task<MovementOutcome>> record)
    {
        if (LedgerTexts.RefusalsOf(texts) is { Count: > 0 } refusals)
        {
            return TypedResults.ValidationProblem(refusals);
        }

        return await record() switch
        {
            { Recorded: { } movement } => TypedResults.Ok(TokenMovementResponse.Of(movement)),
            { Refusal: MovementRefusal.InvalidAmount } => InvalidAmount(),
            { Refusal: var refusal } => RefusedFor(refusal),
        };
    }

    private static ProblemHttpResult RefusedFor(MovementRefusal? refusal) =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: refusal.ToString());

    private static ValidationProblem InvalidAmount() =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            ["amount"] = [$"amount is above zero, at most {TokenMovement.LargestAmount:0}, with {TokenMovement.Decimals} decimals at most."],
        });
}
