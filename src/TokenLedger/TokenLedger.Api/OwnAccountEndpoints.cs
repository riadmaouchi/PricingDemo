using System.Security.Claims;
using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api;

public sealed record OwnMarginResponse(bool IsMeasured, decimal? Required, decimal CollateralValue, decimal? TokensMissing, DateTimeOffset? CallDueAt);

public sealed record OwnMovementResponse(Guid MovementId, [property: WordsOf<MovementKind>] string Kind, bool IsReceived, decimal Amount, DateTimeOffset RecordedAt)
{
    public static OwnMovementResponse Of(TokenMovement movement, string accountId) =>
        new(movement.MovementId, movement.Kind.ToString(), movement.ToAccount == accountId, movement.Amount, movement.Origin.RequestedAt);
}

public sealed record OwnSettlementResponse(
    Guid TradeId,
    bool IsBought,
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    decimal Strike,
    string Right,
    decimal Quantity,
    decimal Premium,
    DateTimeOffset TradedAt,
    DateTimeOffset? SettledAt)
{
    public static OwnSettlementResponse Of(TradeSettlement settlement, string accountId) =>
        new(
            settlement.TradeId,
            settlement.Buyer == accountId,
            settlement.Option.UnderlyingSymbol,
            settlement.Option.ExpiryDate,
            settlement.Option.Strike,
            settlement.Option.Right,
            settlement.Quantity,
            settlement.Premium,
            settlement.TradedAt,
            settlement.SettledAt);
}

public sealed record OwnAccountResponse(
    decimal Balance,
    decimal DollarsAwaitingIssuance,
    decimal Pledged,
    OwnMarginResponse Margin,
    bool SettlementsAreOpen,
    bool IsFrozen,
    IReadOnlyList<OwnMovementResponse> Movements,
    IReadOnlyList<OwnSettlementResponse> Settlements)
{
    public static OwnAccountResponse Of(AccountStatement statement)
    {
        var (account, margin) = (statement.Account, statement.Margin);
        return new OwnAccountResponse(
            account.Balance,
            account.DollarsAwaitingIssuance,
            account.Pledged,
            new OwnMarginResponse(margin.IsMeasured, margin.Required, margin.CollateralValue, margin.TokensMissing, statement.OpenMarginCall?.DueAt),
            statement.SettlementOpening.IsOpen,
            account.Freeze is not null,
            [.. statement.Movements.Select(movement => OwnMovementResponse.Of(movement, account.AccountId))],
            [.. statement.Settlements.Select(settlement => OwnSettlementResponse.Of(settlement, account.AccountId))]);
    }
}

public static class OwnAccountEndpoints
{
    public static IEndpointRouteBuilder MapOwnAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/accounts").WithTags("Accounts")
            .MapGet("/mine", ReadOwnAsync)
            .WithName("readOwnTokenAccount")
            .WithSummary($"Read the token account of the signed-in client: balance, collateral and margin, the latest {ReadAccountStatement.LatestLines} movements and settlements.")
            .RequireScope(TokenLedgerApiScopes.ReadOwn);
        return endpoints;
    }

    private static async Task<Results<Ok<OwnAccountResponse>, ForbidHttpResult>> ReadOwnAsync(ClaimsPrincipal user, ReadAccountStatement statement, CancellationToken cancellationToken) =>
        user.FindFirst("sub")?.Value is { Length: > 0 } clientId
            ? TypedResults.Ok(OwnAccountResponse.Of(await statement.ReadAsync(clientId, cancellationToken)))
            : TypedResults.Forbid();
}
