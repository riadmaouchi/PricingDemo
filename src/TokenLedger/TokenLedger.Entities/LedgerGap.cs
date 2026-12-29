namespace TokenLedger.Entities;

public enum LedgerGapKind
{
    TradeNotInTheLedger,
    TradeKeptDifferently,
    TradeNotInTheBook,
}

public sealed record DeskTrade(Guid TradeId, decimal DeskQuantity, decimal Premium)
{
    public static DeskTrade Of(TradeSettlement settlement) =>
        new(settlement.TradeId, settlement.Seller == TradeSettlement.DeskAccount ? -settlement.Quantity : settlement.Quantity, settlement.Premium);
}

public sealed record LedgerGap(LedgerGapKind Kind, Guid TradeId, DeskTrade? InTheBook, DeskTrade? InTheLedger)
{
    public static IReadOnlyList<LedgerGap> Between(IReadOnlyCollection<DeskTrade> book, IReadOnlyCollection<DeskTrade> ledger)
    {
        var kept = ledger.ToDictionary(trade => trade.TradeId);
        var booked = book.Select(trade => trade.TradeId).ToHashSet();
        return
        [
            .. book.Select(trade => Of(trade, kept.GetValueOrDefault(trade.TradeId))).OfType<LedgerGap>(),
            .. ledger.Where(trade => !booked.Contains(trade.TradeId)).Select(trade => new LedgerGap(LedgerGapKind.TradeNotInTheBook, trade.TradeId, null, trade)),
        ];
    }

    private static LedgerGap? Of(DeskTrade booked, DeskTrade? kept) =>
        kept == booked
            ? null
            : new LedgerGap(kept is null ? LedgerGapKind.TradeNotInTheLedger : LedgerGapKind.TradeKeptDifferently, booked.TradeId, booked, kept);
}
