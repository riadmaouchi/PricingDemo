using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record BookRiskMessage(double WorstLoss, double ResultOfAMoveOnceHedged)
{
    public static BookRiskMessage Of(BookRiskLine risk) => new((double)risk.WorstLoss, (double)risk.ResultOfAMoveOnceHedged);
}

public sealed record RiskAfterTradeMessage(BookRiskMessage Before, BookRiskMessage After, bool IsEstimated, string? Refusal)
{
    public static RiskAfterTradeMessage Of(RiskAfterTrade risk) =>
        new(BookRiskMessage.Of(risk.Before), BookRiskMessage.Of(risk.After), risk.IsEstimated, risk.Refusal);
}

public sealed record TradeRiskMessage(RiskAfterTradeMessage IfClientBuys, RiskAfterTradeMessage IfClientSells)
{
    public static TradeRiskMessage Of(TradeRiskView view) => new(RiskAfterTradeMessage.Of(view.IfClientBuys), RiskAfterTradeMessage.Of(view.IfClientSells));
}
