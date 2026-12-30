using Messaging;
using Quoting.Contracts;
using RequestHistory.Entities;
using RequestHistory.UseCases;

namespace RequestHistory.Adapters;

public sealed class QuoteRequestSettledHandler(ArchiveSettledRequest archiving) : IMessageHandler<QuoteRequestSettled>
{
    public async ValueTask HandleAsync(QuoteRequestSettled message, CancellationToken cancellationToken) =>
        await archiving.ArchiveAsync(ToArchivedRequest(message), cancellationToken);

    public static ArchivedRequest ToArchivedRequest(QuoteRequestSettled settled) =>
        new(
            settled.RequestId,
            settled.ClientId,
            settled.StrategyName,
            [.. settled.Legs.Select(leg => new ArchivedLeg(leg.OptionId, leg.UnderlyingSymbol.Trim().ToUpperInvariant(), leg.ExpiryDate, leg.Strike, leg.Right, leg.Ratio, leg.Direction))],
            settled.Quantity,
            settled.RequestedAt,
            settled.SettledAt,
            ArchivedRequest.OutcomeOf(settled.Outcome),
            settled.TradeId is { } tradeId ? new ArchivedTrade(tradeId, settled.TradeSide ?? string.Empty, settled.TradePrice ?? 0m, settled.ScreenMidAtTrade, settled.DeskDollarDeltaPerPackage) : null,
            settled.RejectionReason,
            [.. settled.Decisions.Select(decision => new ArchivedDecision(decision.DecidedAt, decision.DecidedBy, decision.Kind, decision.Detail))],
            [.. (settled.MarkOuts ?? []).Select(point => new ArchivedMarkOut(point.HorizonInMilliseconds, point.PackageMid, point.DeskMarkOutPerPackage, point.ReadAt))],
            settled.LastBid is null && settled.LastAsk is null ? null : new ArchivedPrices(settled.LastBid, settled.LastAsk));
}
