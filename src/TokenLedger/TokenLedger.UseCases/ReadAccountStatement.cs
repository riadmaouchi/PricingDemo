using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public sealed record AccountStatement(
    TokenAccount Account,
    ClientMargin Margin,
    MarginCall? OpenMarginCall,
    SettlementOpening SettlementOpening,
    IReadOnlyList<TokenMovement> Movements,
    IReadOnlyList<TradeSettlement> Settlements);

public sealed class ReadAccountStatement(
    BrowseTokenLedger ledger, BrowseSettlements settlements, BrowseMarginCalls marginCalls, MeasureMargins margins, ReadSettlementOpening opening)
{
    public const int LatestLines = 20;

    public async Task<AccountStatement> ReadAsync(string accountId, CancellationToken cancellationToken) =>
        new(
            await ledger.FindAccountAsync(accountId, cancellationToken) ?? new TokenAccount(accountId, 0m, 0m),
            await margins.MeasureAsync(accountId, cancellationToken),
            await marginCalls.ListAsync(accountId, openOnly: true, 1, cancellationToken) is [var call, ..] ? call : null,
            await opening.ReadAsync(cancellationToken),
            await ledger.ListMovementsAsync(accountId, LatestLines, cancellationToken),
            await settlements.ListAsync(accountId, awaitingOnly: false, LatestLines, cancellationToken));
}
