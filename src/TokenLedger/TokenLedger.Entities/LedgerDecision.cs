using System.Globalization;

namespace TokenLedger.Entities;

public sealed record LedgerDecision(string Kind, DateTimeOffset DecidedAt, string DecidedBy, string AccountId, string Before, string After, string? Reason = null)
{
    public static LedgerDecision OfRequest(IssuanceRequest request) =>
        new("TokenIssuanceRequested", request.RequestedAt, request.RequestedBy.Name, request.AccountId, "none", $"{IssuanceTo(request.AccountId, request.Amount)} requested");

    public static LedgerDecision OfApproval(TokenMovement issuance) =>
        new(
            "TokenIssuanceApproved",
            issuance.Origin.RequestedAt,
            issuance.Origin.ApprovedBy!,
            issuance.ToAccount!,
            $"requested by {issuance.Origin.RequestedBy}",
            IssuanceTo(issuance.ToAccount!, issuance.Amount));

    public static LedgerDecision OfFreeze(FrozenAccount frozen) =>
        new("TokenAccountFrozen", frozen.Freeze.FrozenAt, frozen.Freeze.FrozenBy.Name, frozen.AccountId, $"{frozen.AccountId} open", $"{frozen.AccountId} frozen", frozen.Freeze.Reason);

    public static LedgerDecision OfLiftedFreeze(FrozenAccount frozen, DateTimeOffset liftedAt, LedgerPerson liftedBy, string reason) =>
        new("TokenAccountReleased", liftedAt, liftedBy.Name, frozen.AccountId, $"{frozen.AccountId} frozen by {frozen.Freeze.FrozenBy.Name}", $"{frozen.AccountId} open", reason);

    private static string IssuanceTo(string accountId, decimal amount) => string.Create(CultureInfo.InvariantCulture, $"{amount:0.######} tokens to {accountId}");
}
