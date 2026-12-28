namespace RequestHistory.Entities;

public sealed record ClientProfit(string ClientId, int Trades, int MeasuredTrades, decimal MarginAtTrade, decimal MarketMove, decimal TradedDollarDelta);

public static class ClientProfits
{
    public const long MeasuredHorizonInMilliseconds = 60_000;

    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    public static IReadOnlyList<ClientProfit> Of(IEnumerable<ArchivedRequest> requests, Func<string, decimal> contractMultiplierOf) =>
        [.. requests
            .Where(request => request.Trade is not null)
            .GroupBy(request => request.ClientId)
            .Select(client => ProfitOf(client.Key, client.Count(), [.. client.Select(request => MeasureOf(request, contractMultiplierOf)).OfType<MeasuredTrade>()]))
            .OrderBy(profit => profit.ClientId, StringComparer.Ordinal)];

    private sealed record MeasuredTrade(decimal Margin, decimal MarketMove, decimal DollarDelta);

    private static ClientProfit ProfitOf(string clientId, int trades, IReadOnlyCollection<MeasuredTrade> measured) =>
        new(clientId, trades, measured.Count, measured.Sum(trade => trade.Margin), measured.Sum(trade => trade.MarketMove), measured.Sum(trade => trade.DollarDelta));

    private static MeasuredTrade? MeasureOf(ArchivedRequest request, Func<string, decimal> contractMultiplierOf)
    {
        if (request.Trade is not { ScreenMidAtTrade: { } mid, DeskDollarDeltaPerPackage: { } delta } trade
            || request.MarkOuts?.FirstOrDefault(point => point.HorizonInMilliseconds == MeasuredHorizonInMilliseconds) is not { } markOut)
        {
            return null;
        }

        var units = request.Quantity * contractMultiplierOf(request.UnderlyingSymbol);
        var margin = trade.ClientSide == "Buy" ? trade.Price - mid : mid - trade.Price;
        return new MeasuredTrade(margin * units, (markOut.DeskMarkOutPerPackage - margin) * units, Math.Abs(delta) * units);
    }
}
